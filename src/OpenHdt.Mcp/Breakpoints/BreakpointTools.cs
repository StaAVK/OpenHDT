using System.ComponentModel;
using System.Text;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Mcp.Values;
using OpenHdt.Session.Breakpoints;

namespace OpenHdt.Mcp.Breakpoints;

/// <summary>The four debug register slots and the software breakpoints as tools.</summary>
[McpServerToolType]
internal sealed class BreakpointTools(SessionHost host)
{
    [McpServerTool(Name = "set_breakpoint")]
    [Description("Set a breakpoint on the halted CPU. Hardware ones take one of four debug register slots, shared by " +
        "their kinds: kind=execute (default) stops before the instruction at the linear address (in real mode " +
        "segment*16+offset); write and access stop after the instruction that touched the memory (x86 cannot watch " +
        "reads only); io watches a port. length 1, 2 or 4 bytes, aligned. With equals the debugger, not the CPU, checks " +
        "the value after each stop and lets the CPU go on if it does not match (a few ms each). kind=software writes " +
        "INT3 over the instruction while the CPU runs, as many as needed, but only in RAM: a byte that does not take " +
        "INT3 (ROM, code run in place) is refused, use execute there; it works only while this server holds the " +
        "adapter. A hardware one goes to every core unless core names one; a software one is in memory, on every core. " +
        "A CPU reset (the BIOS does one early in POST) clears the debug registers and forgets every " +
        "breakpoint: set them after it.")]
    public Task<string> SetAsync([Description("linear address or port, hex string")] string address,
        [Description("execute (default), write, access, io or software")] string kind = "execute",
        [Description("bytes: 1, 2 or 4")] int length = 1,
        [Description("stop only when the value equals this, hex string")] string? equals = null,
        [Description("bits of the value to compare, hex string")] string? mask = null,
        [Description("stop when the value differs instead")] bool not_equal = false,
        [Description(CoreArgument.BreakpointHelp)] int? core = null, CancellationToken ct = default)
    {
        var what = Kind(kind);
        ulong at = Hex.Parse(address, "address");
        ValueCondition? condition = null;
        if (equals is not null)
            condition = new ValueCondition(Hex.ParseUInt32(equals, "equals"), mask is null ? uint.MaxValue : Hex.ParseUInt32(mask, "mask"), not_equal);
        else if (mask is not null || not_equal)
            throw new McpException("mask and not_equal need equals");

        return host.RunAsync(async (session, c) =>
            "set " + BreakpointText.Describe(await session.Breakpoints.SetAsync(what, at, length, condition, CoreArgument.Parse(core), c)), ct);
    }

    [McpServerTool(Name = "clear_breakpoint")]
    [Description("Remove the breakpoint of a kind at an address; with neither kind nor address, remove all.")]
    public Task<string> ClearAsync([Description("execute, write, access, io or software")] string? kind = null,
        [Description("address or port, hex string")] string? address = null, CancellationToken ct = default)
    {
        if (kind is null && address is null)
        {
            return host.RunAsync(async (session, c) =>
            {
                await session.Breakpoints.ClearAllAsync(c);

                return "all breakpoints cleared";
            }, ct);
        }

        if (kind is null || address is null)
            throw new McpException("give both kind and address, or neither to clear all");

        var what = Kind(kind);
        ulong at = Hex.Parse(address, "address");

        return host.RunAsync(async (session, c) =>
            await session.Breakpoints.ClearAsync(what, at, c) ? "cleared" : $"no {kind} breakpoint at {Hex.Address(at)}", ct);
    }

    [McpServerTool(Name = "list_breakpoints")]
    [Description("The breakpoints set, with how many stops were reported and how many a value condition let go on.")]
    public Task<string> ListAsync(CancellationToken ct) => host.RunAsync((session, _) =>
    {
        var points = session.Breakpoints.List;
        if (points.Count == 0)
            return ValueTask.FromResult("no breakpoints");

        var text = new StringBuilder();
        foreach (var point in points)
            text.Append($"{BreakpointText.Describe(point)}  stops {point.Reported}, let go {point.Skipped}\n");

        return ValueTask.FromResult(text.ToString());
    }, ct);

    private static BreakpointKind Kind(string kind) => Choice.Parse(kind, "kind",
        ("execute", BreakpointKind.Execute), ("write", BreakpointKind.Write), ("access", BreakpointKind.Access), ("io", BreakpointKind.Io),
        ("software", BreakpointKind.Software));
}
