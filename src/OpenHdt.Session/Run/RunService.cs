using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Context;
using OpenHdt.Session.Cores;
using OpenHdt.Session.Lease;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Run;

/// <summary>
/// The run control of the protocol CPU, all cores at once: DBREQ# halts the package, a resume lets every core go, a step
/// moves one core. Every command stops the watcher first, so that it never acts on the CPU at the same time; only a
/// resume starts it again. Software breakpoints are written by a resume and taken back at every stop. Leaving SMM is a
/// resume too: RSM to the cores in SMM, the rest of the package let go as by a resume, so every core runs.
/// </summary>
internal sealed class RunService(
    IHdtCpu cpu, Func<CoreSelection, IHdtCpu> cpus, IRegisterService registers, ShortState state, BreakpointTable table,
    DebugRegisters debugRegisters, SoftwareBreakpoints software, TrapStepper trapStepper, CoreReturn coreReturn,
    StopAnalyzer analyzer, StopWatcher watcher, CoreRoster roster, CodeLinearAddress codeAddress, bool stepsAfterReset,
    bool stepsByTrap)
    : IRunService
{
    public const int MaxSteps = 10000;

    private static readonly CodeAddress ResetVector = new(0xF000, 0xFFF0);

    public StopResult? LastStop => watcher.LastStop;

    public async ValueTask<RunState> ReadStateAsync(CancellationToken ct = default)
    {
        // IsHaltedAsync is not checked by the core: it is the one that tells a CPU gone from HDT
        bool takenForHalted = cpu.IsInHdt;
        if (await cpu.IsHaltedAsync(ct))
            return RunState.Halted;

        return takenForHalted ? RunState.LeftHdt : RunState.Running;
    }

    public async ValueTask<RunState> HaltAsync(CancellationToken ct = default)
    {
        // after this the last cycle of the watcher is over: the CPU runs again, or it is halted with its stop kept
        await watcher.StopAsync();

        bool takenForHalted = cpu.IsInHdt;
        if (await cpu.IsHaltedAsync(ct))
        {
            // DBRDY high says some core is in HDT, not every one [H]
            await cpu.HaltAsync(ct);
            await KeepFoundStopAsync(ct);

            return RunState.Halted;
        }

        await cpu.HaltAsync(ct);
        state.SetEntries(HdtEntry.Halt);
        await software.RemoveAsync(ct);

        return takenForHalted ? RunState.LeftHdt : RunState.Running;
    }

    public ValueTask ResumeAsync(CancellationToken ct = default) => ResumeWithAsync(ResumeEveryCoreAsync, ct);

    /// <summary>
    /// A resume that takes the cores of <paramref name="smm"/> out of SMM: RSM to each of them, RESUME or RESUME_IP to the
    /// other cores, one core at a time. RSM by the mask of one core lets only that core go and leaves the other in HDT,
    /// so that the package is half halted (BH_E4/E9, 2026-11-29) [H]; a core in SMM not named runs on in its SMI handler.
    /// The caller has checked that every core of the mask is in SMM.
    /// </summary>
    internal ValueTask ResumeLeavingSmmAsync(CoreSelection smm, CancellationToken ct) =>
        ResumeWithAsync(c => LetGoLeavingSmmAsync(smm, c), ct);

    // the same steps for every way of letting the CPU go, only the commands that let the cores go differ
    private async ValueTask ResumeWithAsync(Func<CancellationToken, ValueTask> letGo, CancellationToken ct)
    {
        await watcher.StopAsync();
        watcher.LastStop = null;

        // INT3 stops before it executes [H]: the instruction under it goes first, with no INT3 in memory, in every core
        // that stands on one
        foreach (int core in await roster.EachAsync(CoreSelection.All, ct))
        {
            if (await software.UnderCpuAsync(core, ct) is not null)
                await StepOnceAsync(core, ct);
        }

        await software.InsertAsync(ct);

        // RESUME goes on from the internal state and drops what was written; RESUME_IP takes it, and spoils nothing
        // after writes of debug SRBs, PHYS_TYPE or MSRs either (K8 DH_E6, 17 resumes, 2026-11-26) [H], nor in a core
        // where nothing was written (BH_E4/E9, 2026-11-28) [H]: one for every core when any was written
        await letGo(ct);

        // a CPU that stops again at once is the watcher's first poll
        watcher.Start();
    }

    public async ValueTask StepAsync(int count = 1, CoreSelection? cores = null, CancellationToken ct = default)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(count, MaxSteps);
        int core = (await roster.OneAsync(cores, ct)).Core;

        await watcher.StopAsync();
        watcher.LastStop = null;

        for (int i = 0; i < count; i++)
            await StepOnceAsync(core, ct);
    }

    public async ValueTask<StopResult?> WaitStoppedAsync(TimeSpan timeout, CancellationToken ct = default)
    {
        ThrowFault();
        if (!watcher.IsRunning)
        {
            if (watcher.LastStop is { } kept)
                return kept;

            if (await cpu.IsHaltedAsync(ct))
            {
                await cpu.HaltAsync(ct);

                return await KeepFoundStopAsync(ct);
            }

            // running, but not watched: let go in an earlier lease
            watcher.Start();
        }

        await watcher.WaitAsync(timeout, ct);
        ThrowFault();

        return watcher.IsRunning ? null : watcher.LastStop;
    }

    public async ValueTask ResetCpuAsync(HdtResetKind kind, CancellationToken ct = default)
    {
        await watcher.StopAsync();
        watcher.LastStop = null;
        await cpu.ResetCpuAsync(kind, ct);
        await AfterResetAsync(ct);
    }

    public async ValueTask ResetBoardAsync(CancellationToken ct = default)
    {
        await watcher.StopAsync();
        watcher.LastStop = null;
        await cpu.ResetBoardAsync(ct);
        await AfterResetAsync(ct);
    }

    /// <summary>
    /// Ends the watch before the adapter is let go: a poll must not take the adapter again. INT3 bytes come out of
    /// memory: another process does not know the original ones, and the CPU does not pass INT3 without them. A CPU the
    /// session halted for it runs on.
    /// </summary>
    internal async ValueTask ForgetAsync()
    {
        await watcher.StopAsync();
        watcher.LastStop = null;
        if (table.Inserted.Count == 0)
            return;

        bool running = !await cpu.IsHaltedAsync();
        await cpu.HaltAsync();

        await software.RemoveAsync(CancellationToken.None);
        if (!running)
            return;

        await ResumeEveryCoreAsync(CancellationToken.None);
    }

    // one core at a time, core 0 last: while core 0 runs, core 0 answers for the others (status 0x40A, BH_E4/E9,
    // 2026-11-28) [H], and RESUME_IP to core 1 then RESUME to core 0 let both go (2026-11-28) [H]. A core let go takes
    // the link out of HDT while the others are still in it: DBRDY is read again before each
    private async ValueTask LetGoLeavingSmmAsync(CoreSelection smm, CancellationToken ct)
    {
        var code = state.ContextWritten ? HdtResumeKind.ResumeIp : HdtResumeKind.Resume;
        var inSmm = await roster.EachAsync(smm, ct);
        foreach (int core in (await roster.EachAsync(CoreSelection.All, ct)).OrderByDescending(c => c))
        {
            var one = cpus(CoreSelection.Single(core));
            await one.IsHaltedAsync(ct);
            await one.ResumeAsync(inSmm.Contains(core) ? HdtResumeKind.ResumeRsm : code, ct);
        }

        state.Taken(CoreSelection.All);
    }

    private async ValueTask ResumeEveryCoreAsync(CancellationToken ct)
    {
        var code = state.ContextWritten ? HdtResumeKind.ResumeIp : HdtResumeKind.Resume;
        await cpu.ResumeAsync(code, ct);
        state.Taken(CoreSelection.All);
    }

    // a CPU found halted with no stop kept stopped by itself: between the last poll and the end of the watch, or while
    // the adapter was released
    private async ValueTask<StopResult> KeepFoundStopAsync(CancellationToken ct)
    {
        if (watcher.LastStop is { } kept)
            return kept;

        var found = (await analyzer.AnalyzeAsync(checkCondition: false, ct))!;
        watcher.LastStop = found;

        return found;
    }

    private void ThrowFault()
    {
        if (watcher.TakeFault() is { } fault)
            throw new InvalidOperationException($"the watch of the running CPU failed: {fault.Message}", fault);
    }

    private async ValueTask AfterResetAsync(CancellationToken ct)
    {
        state.Taken(CoreSelection.All);
        state.SetEntries(HdtEntry.Halt);
        table.Forget();
        if (!stepsAfterReset)
            return;

        // the step of the core, not StepOnceAsync: the table is empty, and DR7 read before the step is the old one
        await cpu.StepAsync(ct);
        var at = await CodeAddress.ReadAsync(registers, ct: ct);
        if (at != ResetVector)
            throw new InvalidOperationException($"after the reset and one step the CPU is at {at.Cs:X4}:{at.Ip:X8}, not at F000:FFF0");
    }

    // a step does not move from under an execute breakpoint, and a step through IN/OUT with a trap armed hangs [H]: with
    // any trap of the core every breakpoint of it is off for the step, otherwise only the execute one under the core.
    // They are armed again only after a step that worked: a failed one is reported as it is
    private async ValueTask StepOnceAsync(int core, CancellationToken ct)
    {
        var mask = CoreSelection.Single(core);
        Func<Breakpoint, bool>? during = null;
        if (table.AnyTrapOn(core))
        {
            during = _ => false;
        }
        else if (table.AnyExecuteOn(core))
        {
            ulong linear = await codeAddress.ReadAsync(core, ct);
            var under = table.HardwareOn(core).FirstOrDefault(b => b.Kind == BreakpointKind.Execute && b.Address == linear);
            if (under is not null)
                during = b => b != under;
        }

        if (during is not null)
            await debugRegisters.WriteDr7Async(core, during, ct);

        if (stepsByTrap && state.EntryOf(core) == HdtEntry.Debug)
        {
            await trapStepper.StepAsync(core, ct);
        }
        else
        {
            // DBRDY rising says some core is in HDT, not this one [H]
            await cpus(mask).StepAsync(ct);
            state.SetEntry(core, HdtEntry.Halt);
            if (await coreReturn.WaitAsync(core, ct) is null)
                throw new HdtException(HdtError.StepTimeout, $"core {core} did not stop after SINGLE_STEP: halted by DBREQ#");
        }

        if (during is not null)
            await debugRegisters.WriteDr7Async(core, _ => true, ct);
    }
}
