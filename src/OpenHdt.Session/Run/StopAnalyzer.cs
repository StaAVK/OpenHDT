using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Context;
using OpenHdt.Session.Cores;
using OpenHdt.Session.Lease;
using OpenHdt.Session.Memory;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Run;

/// <summary>
/// Why a CPU that halted by itself stopped, core by core, every core halted: the breakpoint by DR6 of the core, which is
/// cleared, and its condition on the value; a software breakpoint by CS base + rIP of the core, since INT3 leaves DR6 as it
/// was [H]. A breakpoint of one core stops only that core (BH_E4/E9, 2026-11-28) [H]; the caller halted the others. A
/// stop on an execute breakpoint gets RF in its core, so that the next resume does not stop on the same instruction
/// again. A reported stop puts the original bytes back.
/// </summary>
internal sealed class StopAnalyzer(IRegisterService registers, ShortState state, BreakpointTable table, DebugRegisters debugRegisters,
    SoftwareBreakpoints software, IMemoryService memory, CoreRoster roster, bool stepsByTrap)
{
    /// <param name="checkCondition">
    /// False for a stop found by a halt: it is reported as it is, the condition is not checked again.
    /// </param>
    /// <returns>
    /// The stop to report; null for a stop to let run on: only conditions that did not hold and stray steps by TF. The
    /// first core with a breakpoint names the stop; every breakpoint that stopped a core counts it.
    /// </returns>
    public async ValueTask<StopResult?> AnalyzeAsync(bool checkCondition, CancellationToken ct)
    {
        var hits = new List<(int Core, Breakpoint Hit)>();
        var debugEntries = new List<int>();
        bool letRun = false;
        foreach (int core in await roster.EachAsync(CoreSelection.All, ct))
        {
            var (hit, stray) = await HardwareOfAsync(core, ct);
            if (hit is not null || stray)
                debugEntries.Add(core);

            if (checkCondition && hit?.Condition is { } condition && !await HoldsAsync(core, hit, condition, ct))
            {
                hit.Skipped++;
                hit = null;
                letRun = true;
            }

            // PUSHF under a step by TF put TF on the stack of the program, and its POPF set it again: the core stopped
            // one instruction after it, where nobody asked
            if (stray)
            {
                var flags = await registers.ReadGprAsync(ContextNames.Flags, Core(core), ct);
                await registers.WriteGprAsync(ContextNames.Flags, flags.WithBit(X86Bits.RflagsTf, false), Core(core), ct);
                letRun |= checkCondition;
            }

            hit ??= await software.InsertedAtAsync(core, ct);
            if (hit is not null)
            {
                hits.Add((core, hit));
                if (!debugEntries.Contains(core))
                    debugEntries.Add(core);
            }
        }

        // a core with no breakpoint was halted by DBREQ#; with none known at all every core is taken as come through #DB
        if (debugEntries.Count == 0)
        {
            state.SetEntries(HdtEntry.Debug);
        }
        else
        {
            state.SetEntries(HdtEntry.Halt);
            foreach (int core in debugEntries)
                state.SetEntry(core, HdtEntry.Debug);
        }

        if (hits.Count == 0 && letRun)
            return null;

        await software.RemoveAsync(ct);

        foreach (var (core, hit) in hits)
        {
            hit.Reported++;
            if (hit.Kind == BreakpointKind.Execute)
                await SetResumeFlagAsync(core, ct);
        }

        if (hits.Count == 0)
            return new StopResult(await CodeAddress.ReadAsync(registers, ct: ct), null);

        var (first, named) = hits[0];

        return new StopResult(await CodeAddress.ReadAsync(registers, Core(first), ct), named, first);
    }

    // a step by TF is only the session's on K8; it reads DR6 then to catch the TF a step left to the program
    private async ValueTask<(Breakpoint? Hit, bool Stray)> HardwareOfAsync(int core, CancellationToken ct)
    {
        if (!table.AnyHardware && !stepsByTrap)
            return (null, false);

        var dr6 = await debugRegisters.ReadStatusAsync(core, ct);
        var hit = debugRegisters.HitOf(core, dr6);
        bool stray = hit is null && stepsByTrap && dr6[X86Bits.Dr6Bs];
        // Bn of DR6 stay set until written: left there, they would name this breakpoint at the next stop too
        if (hit is not null || stray)
            await debugRegisters.ClearStatusAsync(core, ct);

        return (hit, stray);
    }

    // an execute breakpoint fires before its instruction: without RF the first instruction after a resume would stop
    // there again. RF lets one instruction pass, and the CPU clears it itself. The write of a GPR makes the next resume
    // RESUME_IP, as HDT 7 does [H]
    private async ValueTask SetResumeFlagAsync(int core, CancellationToken ct)
    {
        var flags = await registers.ReadGprAsync(ContextNames.Flags, Core(core), ct);
        if (!flags[X86Bits.RflagsRf])
            await registers.WriteGprAsync(ContextNames.Flags, flags.WithBit(X86Bits.RflagsRf, true), Core(core), ct);
    }

    // the data after the access, by the linear address of the watch: the CPU has just written it and it is still in the
    // cache of the core, which DRAM write-back sees (K8 DH_E6, 2026-11-24) [H]
    private async ValueTask<bool> HoldsAsync(int core, Breakpoint watch, ValueCondition condition, CancellationToken ct)
    {
        var bytes = await memory.ReadLinearAsync(HdtPhysType.Default, watch.Address, watch.Length, Core(core), ct);
        uint value = 0;
        for (int i = 0; i < bytes.Length; i++)
            value |= (uint)bytes[i] << 8 * i;

        uint lengthMask = watch.Length >= 4 ? uint.MaxValue : (1u << 8 * watch.Length) - 1;
        bool equal = ((value ^ condition.Value) & condition.Mask & lengthMask) == 0;

        return equal != condition.NotEqual;
    }

    private static CoreSelection Core(int core) => CoreSelection.Single(core);
}
