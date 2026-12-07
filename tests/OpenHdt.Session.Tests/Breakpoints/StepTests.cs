using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Breakpoints;

namespace OpenHdt.Session.Tests.Breakpoints;

/// <summary>
/// Breakpoints off for a step: a step does not move from under an execute breakpoint, and a step through IN/OUT
/// with a trap armed hangs [H]. The model records DR7 as the step sees it.
/// </summary>
public sealed class StepTests
{
    private const ulong G0 = 2;
    private const ulong G1 = 8;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ATrap_AllOffForTheStep()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x2000, ct: Ct);
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, 0x46C, 4, ct: Ct);
        var seen = Record(rig);

        await rig.Session.Run.StepAsync(1, ct: Ct);

        Assert.Equal(0UL, seen.Single() & 0xFF);
        Assert.Equal(G0 | G1, rig.Core.Srb[SessionRig.Dr7] & 0xFF);
    }

    [Fact]
    public async Task ExecuteUnderTheCpu_OnlyItOff()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.CsBase] = 0xF_0000;
        rig.Core.Gpr[FakeHdtCore.Rip] = 0xE858;
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0xF_E858, ct: Ct);
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0xF_E85E, ct: Ct);
        var seen = Record(rig);

        await rig.Session.Run.StepAsync(1, ct: Ct);

        Assert.Equal(G1, seen.Single() & 0xFF);
        Assert.Equal(G0 | G1, rig.Core.Srb[SessionRig.Dr7] & 0xFF);
    }

    [Fact]
    public async Task ExecuteElsewhere_Dr7Untouched()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Gpr[FakeHdtCore.Rip] = 0x1000;
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x2000, ct: Ct);
        int miscs = rig.Miscs().Count();
        var seen = Record(rig);

        await rig.Session.Run.StepAsync(1, ct: Ct);

        Assert.Equal(G0, seen.Single() & 0xFF);
        Assert.DoesNotContain(7, rig.Miscs().Skip(miscs));
    }

    private static List<ulong> Record(SessionRig rig)
    {
        var seen = new List<ulong>();
        rig.Model.Stepped = _ => seen.Add(rig.Core.Srb[SessionRig.Dr7]);

        return seen;
    }
}
