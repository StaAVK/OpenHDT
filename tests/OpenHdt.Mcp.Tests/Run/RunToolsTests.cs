using ModelContextProtocol;
using OpenHdt.Mcp.Run;

namespace OpenHdt.Mcp.Tests.Run;

/// <summary>Halt, run, step, wait, reset as tools.</summary>
public sealed class RunToolsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Halt_RunningThenAlreadyHalted()
    {
        await using var rig = new McpRig(startHalted: false);
        var tools = new RunTools(rig.Host);

        Assert.StartsWith("halted at ", await tools.HaltAsync(Ct));
        Assert.StartsWith("was already halted at ", await tools.HaltAsync(Ct));
    }

    [Fact]
    public async Task ResumeThenWait_StillRunning_ThenHalt()
    {
        await using var rig = new McpRig();
        var tools = new RunTools(rig.Host);

        Assert.Equal("running", await tools.ResumeAsync(Ct));
        Assert.Equal("still running", await tools.WaitStoppedAsync(1, Ct));
        Assert.StartsWith("halted at ", await tools.HaltAsync(Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.WaitStoppedAsync(0, Ct));
    }

    [Fact]
    public async Task Step_TellsTheCount()
    {
        await using var rig = new McpRig();

        Assert.Equal("25 step(s)", await new RunTools(rig.Host).StepAsync(25, ct: Ct));
    }

    [Fact]
    public async Task ResetHalt_KindsAndAnUnknownOne()
    {
        await using var rig = new McpRig();
        var tools = new RunTools(rig.Host);

        Assert.EndsWith("after a hardware reset", await tools.ResetHaltAsync(ct: Ct));
        Assert.EndsWith("after a board reset", await tools.ResetHaltAsync("Board", Ct));
        var error = await Assert.ThrowsAsync<McpException>(() => tools.ResetHaltAsync("cold", Ct));
        Assert.Equal("kind: 'cold' is not one of hardware, init, board", error.Message);
    }
}
