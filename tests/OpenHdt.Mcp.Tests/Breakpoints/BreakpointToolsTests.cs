using ModelContextProtocol;
using OpenHdt.Mcp.Breakpoints;

namespace OpenHdt.Mcp.Tests.Breakpoints;

/// <summary>The debug register slots as tools.</summary>
public sealed class BreakpointToolsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task SetListClear()
    {
        await using var rig = new McpRig();
        var tools = new BreakpointTools(rig.Host);

        Assert.Equal("set slot 0: execute 000FE858 length 1", await tools.SetAsync("F_E858", ct: Ct));
        Assert.Equal("set slot 1: write 0000046C length 4 != 00000012 mask 000000FF",
            await tools.SetAsync("46C", "write", 4, "12", "FF", true, ct: Ct));
        Assert.Equal("slot 0: execute 000FE858 length 1  stops 0, let go 0\nslot 1: write 0000046C length 4 != 00000012 mask 000000FF  stops 0, let go 0\n",
            await tools.ListAsync(Ct));

        Assert.Equal("cleared", await tools.ClearAsync("execute", "FE858", Ct));
        Assert.Equal("no io breakpoint at 00000080", await tools.ClearAsync("io", "80", Ct));
        Assert.Equal("all breakpoints cleared", await tools.ClearAsync(ct: Ct));
        Assert.Equal("no breakpoints", await tools.ListAsync(Ct));
    }

    // a 64-bit address is parsed whole; K7 refuses it, as a linear address of K7 has 32 bits
    [Fact]
    public async Task A64BitAddress_IsParsed_K7RefusesIt()
    {
        await using var rig = new McpRig();
        var tools = new BreakpointTools(rig.Host);

        var error = await Assert.ThrowsAsync<McpException>(() => tools.SetAsync("FFFFFFFF_B1B61C74", ct: Ct));

        Assert.Contains("FFFFFFFFB1B61C74", error.Message, StringComparison.Ordinal);
        Assert.Equal("no breakpoints", await tools.ListAsync(Ct));
    }

    [Fact]
    public async Task Software_NoSlot()
    {
        await using var rig = new McpRig();
        var tools = new BreakpointTools(rig.Host);

        Assert.Equal("set software 00001000", await tools.SetAsync("1000", "software", ct: Ct));
        Assert.Equal("software 00001000  stops 0, let go 0\n", await tools.ListAsync(Ct));
        Assert.Equal("cleared", await tools.ClearAsync("software", "1000", Ct));
    }

    [Fact]
    public async Task AMaskWithoutEquals_OrKindWithoutAddress_AreRefused()
    {
        await using var rig = new McpRig();
        var tools = new BreakpointTools(rig.Host);

        await Assert.ThrowsAsync<McpException>(() => tools.SetAsync("46C", "write", mask: "FF", ct: Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.ClearAsync("write", ct: Ct));
    }
}
