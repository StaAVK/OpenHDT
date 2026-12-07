using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Context;
using OpenHdt.Session.Lease;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Run;

/// <summary>
/// One step of one core by TF: rFLAGS.TF, RESUME_IP by the mask of the core, and #DB brings the core back into HDT one
/// instruction later with DR6.BS; the other cores stay halted (BH_E4/E9, 2026-11-28) [H]. On K8 after a stop through #DB
/// this works where SINGLE_STEP lets the CPU go (DH_E6, 2026-11-22, 2026-11-26) [H].
/// </summary>
internal sealed class TrapStepper(Func<CoreSelection, IHdtCpu> cpus, IRegisterService registers, ShortState state,
    DebugRegisters debugRegisters, int hdtDebugBit, CoreReturn coreReturn)
{
    /// <exception cref="HdtException">The core did not come back within the step timeout; the package is halted.</exception>
    public async ValueTask StepAsync(int core, CancellationToken ct)
    {
        var mask = CoreSelection.Single(core);

        // without HDT_DBG the #DB of the step goes to the handler of the program
        var config = await registers.ReadMsrAsync(ContextNames.HdtConfig, mask, ct);
        if (!config[hdtDebugBit])
            await registers.WriteMsrAsync(ContextNames.HdtConfig, config.WithBit(hdtDebugBit, true), mask, ct);

        var flags = await registers.ReadGprAsync(ContextNames.Flags, mask, ct);
        await registers.WriteGprAsync(ContextNames.Flags, flags.WithBit(X86Bits.RflagsTf, true), mask, ct);
        await cpus(mask).ResumeAsync(HdtResumeKind.ResumeIp, ct);
        state.Taken(mask);

        var after = await coreReturn.WaitAsync(core, ct);
        bool stopped = after is not null;

        state.SetEntry(core, stopped ? HdtEntry.Debug : HdtEntry.Halt);
        flags = after ?? await registers.ReadGprAsync(ContextNames.Flags, mask, ct);
        await registers.WriteGprAsync(ContextNames.Flags, flags.WithBit(X86Bits.RflagsTf, false), mask, ct);
        await debugRegisters.ClearStatusAsync(core, ct);
        if (!config[hdtDebugBit])
            await registers.WriteMsrAsync(ContextNames.HdtConfig, config, mask, ct);

        if (!stopped)
            throw new HdtException(HdtError.StepTimeout, $"core {core} did not stop after a step by TF: halted by DBREQ#");
    }
}
