using ModelContextProtocol;
using OpenHdt.Hdt.Errors;
using OpenHdt.Mcp.Adapter;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Mcp.Registers;

namespace OpenHdt.Mcp.Tests.Hosting;

/// <summary>The session of the server: opened by the first tool, released only on request, errors as tool errors.</summary>
public sealed class SessionHostTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NothingIsOpenedBeforeTheFirstTool_AndReleaseThenHasNothingToLetGo()
    {
        await using var rig = new McpRig();

        Assert.Equal("adapter was not held", await new AdapterTools(rig.Host).ReleaseAsync(Ct));
        Assert.Equal(0, rig.Adapters);
    }

    [Fact]
    public async Task TheFirstToolOpens_ReleaseLetsGo_TheNextToolTakesItAgain()
    {
        await using var rig = new McpRig();
        var adapter = new AdapterTools(rig.Host);

        Assert.Contains("adapter: held", await adapter.CpuInfoAsync(Ct));
        Assert.Equal("adapter released", await adapter.ReleaseAsync(Ct));
        Assert.Contains("Gpr:rAX", await new RegisterTools(rig.Host).SearchAsync("rax", ct: Ct));
        Assert.Equal(1, rig.Adapters);

        Assert.Equal("adapter held", await adapter.AcquireAsync(Ct));
        Assert.Equal(2, rig.Adapters);
    }

    [Fact]
    public async Task CpuInfo_IdcodeNameStateCoresAndMode()
    {
        await using var rig = new McpRig();

        var info = await new AdapterTools(rig.Host).CpuInfoAsync(Ct);

        Assert.Equal("IDCODE 006A0003  Made-up K7  generation K7\nstate: halted\ncores: 1\nmode: real, 16-bit code\nadapter: held", info);
    }

    [Fact]
    public async Task ARunningCpu_TheSessionErrorSaysHaltFirst()
    {
        await using var rig = new McpRig(startHalted: false);

        var error = await Assert.ThrowsAsync<McpException>(() => new RegisterTools(rig.Host).ReadAsync(["rAX"], ct: Ct));

        Assert.EndsWith("(halt first)", error.Message);
        Assert.IsType<HdtException>(error.InnerException);
    }

    [Fact]
    public void KnownExceptionsKeepTheirMessage_OthersAddTheirType_CancellationPasses()
    {
        Assert.Equal("no field X", ToolErrors.Translate(new KeyNotFoundException("no field X"))!.Message);
        Assert.Equal("NullReferenceException: boom", ToolErrors.Translate(new NullReferenceException("boom"))!.Message);
        Assert.Equal("LeftHdt: gone", ToolErrors.Translate(new HdtException(HdtError.LeftHdt, "gone"))!.Message);
        Assert.Null(ToolErrors.Translate(new OperationCanceledException()));
        Assert.Null(ToolErrors.Translate(new McpException("as is")));
    }

    [Fact]
    public async Task CallsGoOneAtATime()
    {
        await using var rig = new McpRig();
        var tools = new RegisterTools(rig.Host);

        var all = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => tools.ReadAsync(["rAX", "rIP"], ct: Ct)));

        Assert.All(all, a => Assert.StartsWith("Gpr:rAX = 00000000\nGpr:rIP = ", a));
        Assert.Empty(rig.Model.Violations);
    }
}
