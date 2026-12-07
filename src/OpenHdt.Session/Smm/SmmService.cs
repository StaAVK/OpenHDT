using OpenHdt.Database.Model;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Context;
using OpenHdt.Session.Cores;
using OpenHdt.Session.Registers;
using OpenHdt.Session.Run;

namespace OpenHdt.Session.Smm;

/// <summary>
/// MISC SMI and RSM of the protocol CPU by the mask of the cores; whether a core is in SMM by
/// <see cref="ContextNames.InSmm"/>. The halt after SMI is DBREQ#, for the whole package; leaving SMM is a resume of
/// the run service.
/// </summary>
internal sealed class SmmService(IHdtCpu package, Func<CoreSelection, IHdtCpu> cpus, IRegisterService registers,
    RegisterSetContent set, CoreRoster roster, RunService run) : ISmmService
{
    public async ValueTask EnterAsync(CoreSelection? cores = null, CancellationToken ct = default)
    {
        var selected = await roster.OneOrAllAsync(cores, ct);
        var each = await roster.EachAsync(selected, ct);

        // halted at once: the SMI handler of the BIOS must not get far (on the bench, 2026-10-27) [H]. SMI to every core
        // took both cores of BH_E4/E9 into SMM (2026-11-28) [H]
        await cpus(selected).ResumeAsync(HdtResumeKind.ResumeSmi, ct);
        await package.HaltAsync(ct);

        foreach (int core in each)
        {
            if (!await InSmmAsync(core, ct))
                throw new InvalidOperationException($"core {core} is not in SMM after SMI (DebugStatus.DS_SMM is clear)");
        }
    }

    // RSM outside SMM loads garbage and breaks the board [H]: nothing goes out unless DS_SMM is set in every core of the
    // mask. Leaving SMM lets the CPU go, every core of it, as a resume does
    public async ValueTask LeaveAsync(CoreSelection? cores = null, CancellationToken ct = default)
    {
        var selected = await roster.OneOrAllAsync(cores, ct);
        foreach (int core in await roster.EachAsync(selected, ct))
        {
            if (!await InSmmAsync(core, ct))
                throw new InvalidOperationException($"core {core} is not in SMM (DebugStatus.DS_SMM is clear): RSM refused");
        }

        await run.ResumeLeavingSmmAsync(selected, ct);
    }

    private async ValueTask<bool> InSmmAsync(int core, CancellationToken ct)
    {
        var status = await registers.ReadMsrAsync(ContextNames.DebugStatus, CoreSelection.Single(core), ct);

        return status[set.Find(RegisterSpace.Msr, ContextNames.DebugStatus).Field(ContextNames.InSmm).Lo];
    }
}
