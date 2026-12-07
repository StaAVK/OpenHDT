using ModelContextProtocol;
using OpenHdt.Hdt.Frames;
using OpenHdt.Mcp.Breakpoints;
using OpenHdt.Mcp.Run;
using OpenHdt.Mcp.Values;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Run;

namespace OpenHdt.Mcp.Tests.Values;

/// <summary>The argument core of the tools and how a core reads in answers.</summary>
public sealed class CoreArgumentTests
{
    [Fact]
    public void Omitted_IsNull_ANumber_IsThatCore()
    {
        Assert.Null(CoreArgument.Parse(null));
        Assert.Equal(CoreSelection.Single(1), CoreArgument.Parse(1));
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(32)]
    public void OutOfRange_IsRefused(int core) => Assert.Throws<McpException>(() => CoreArgument.Parse(core));

    [Fact]
    public void Stop_OfCore1_SaysSo()
    {
        var point = new Breakpoint(0, BreakpointKind.Execute, 0x2000, 1, null, CoreSelection.All);

        Assert.Equal("stopped at 0010:00002000 of core 1 on slot 0: execute 00002000 length 1",
            RunText.Stop(new StopResult(new CodeAddress(0x10, 0x2000), point, 1)));
        Assert.Equal("stopped at 0010:00002000", RunText.Stop(new StopResult(new CodeAddress(0x10, 0x2000), null)));
    }

    [Fact]
    public void Breakpoint_OfOneCore_SaysWhich()
    {
        var point = new Breakpoint(2, BreakpointKind.Write, 0x9FC00, 4, null, CoreSelection.Single(1));

        Assert.Equal("slot 2 of core 1: write 0009FC00 length 4", BreakpointText.Describe(point));
    }
}
