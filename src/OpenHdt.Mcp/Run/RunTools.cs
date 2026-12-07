using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OpenHdt.Hdt.Operations;
using OpenHdt.Mcp.Breakpoints;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Mcp.Values;
using OpenHdt.Session.Run;

namespace OpenHdt.Mcp.Run;

/// <summary>Halt, run, step, reset as tools.</summary>
[McpServerToolType]
internal sealed class RunTools(SessionHost host)
{
    private const int MaxWaitMs = 300_000;

    [McpServerTool(Name = "halt")]
    [Description("Halt the CPU, every core (DBREQ#, wait for HDT), and return where core 0 stopped. On a halted CPU it checks DBRDY " +
        "first: a CPU that left HDT by itself (board reset, CF9, power) is taken again. If DBRDY does not rise the CPU " +
        "hangs on a bus cycle (code fetched from the bus, a stuck I/O cycle such as reading SMBus status right after a " +
        "start); only reset_halt kind=board helps.")]
    public Task<string> HaltAsync(CancellationToken ct) => host.RunAsync(async (session, c) =>
    {
        var found = await session.Run.HaltAsync(c);
        var at = await CodeAddress.ReadAsync(session.Registers, ct: c);
        var text = found switch
        {
            RunState.LeftHdt => $"the CPU had left HDT by itself; halted again at {at}",
            RunState.Running => $"halted at {at}",
            _ => $"was already halted at {at}",
        };

        if (found != RunState.Halted || session.Run.LastStop is not { Hit: { } hit } stop)
            return text;

        return stop.Core is { } core && core != 0 ? $"{text}; core {core} stopped on {BreakpointText.Describe(hit)}" : $"{text} on {BreakpointText.Describe(hit)}";
    }, ct);

    [McpServerTool(Name = "resume")]
    [Description("Let the CPU run, every core; returns at once. After register writes the CPU starts from the written CS:EIP. It " +
        "runs until halt or until it stops by itself (wait_stopped); stops of a condition that does not hold are let run " +
        "on in the background.")]
    public Task<string> ResumeAsync(CancellationToken ct) => host.RunAsync(async (session, c) =>
    {
        await session.Run.ResumeAsync(c);

        return "running";
    }, ct);

    [McpServerTool(Name = "step")]
    [Description("Execute instructions one by one on one core of a halted CPU; the other cores stay halted. Read CS Sel " +
        "and rIP of that core for where it is.")]
    public Task<string> StepAsync([Description("instructions, 1..10000")] int count = 1, [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default) =>
        host.RunAsync(async (session, c) =>
        {
            await session.Run.StepAsync(count, CoreArgument.Parse(core), c);

            return $"{count} step(s)" + (core is { } n ? $" of core {n}" : "");
        }, ct);

    [McpServerTool(Name = "wait_stopped")]
    [Description("Wait until a running CPU stops by itself (a breakpoint, a reset, an exception). Returns where, on " +
        "which breakpoint and core, or that it still runs. A stop of one core halts the others.")]
    public Task<string> WaitStoppedAsync([Description("milliseconds, 1..300000")] int timeout_ms = 1000, CancellationToken ct = default)
    {
        if (timeout_ms is < 1 or > MaxWaitMs)
            throw new McpException($"timeout_ms: {timeout_ms} is out of 1..{MaxWaitMs}");

        return host.RunAsync(async (session, c) =>
            await session.Run.WaitStoppedAsync(TimeSpan.FromMilliseconds(timeout_ms), c) is { } stop ? RunText.Stop(stop) : "still running", ct);
    }

    [McpServerTool(Name = "reset_halt")]
    [Description("Reset and halt on the reset vector. kind=hardware (default) and init send RESUME_RESET / RESUME_INIT " +
        "to a halted CPU; this is NOT a real reset: the chipset keeps its setup, memory lives, breakpoints in the CPU " +
        "are lost; MSRs and MTRRs keep their values on K7, on K8 they start over. The real reset is kind=board: " +
        "SYS_RST# with DBREQ# held; it works on a running CPU too and resets the whole board (memory is lost, the " +
        "chipset starts over). On K8 the CPU halts before its context is loaded, so one step follows the reset and " +
        "brings it to F000:FFF0.")]
    public Task<string> ResetHaltAsync([Description("hardware, init or board")] string kind = "hardware", CancellationToken ct = default)
    {
        var reset = Choice.Parse(kind, "kind", ("hardware", (HdtResetKind?)HdtResetKind.ResumeReset), ("init", HdtResetKind.ResumeInit), ("board", null));

        return host.RunAsync(async (session, c) =>
        {
            if (reset is { } cpu)
                await session.Run.ResetCpuAsync(cpu, c);
            else
                await session.Run.ResetBoardAsync(c);

            return $"halted after a {kind.Trim().ToLowerInvariant()} reset";
        }, ct);
    }
}
