using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Run;

namespace OpenHdt.Session.Tests.Breakpoints;

/// <summary>RF on the resume and the stops of breakpoints in Run; the model plays the stop by DR6 and a halt.</summary>
public sealed class StopTests
{
    private const int ResumeIp = 0;
    private const ulong Rf = 1UL << 16;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    // setting the breakpoint writes its SRBs, so the resume is RESUME_IP
    [Fact]
    public async Task Execute_NoStopOnIt_ResumeWritesNoRf()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(0UL, rig.Core.Gpr[FakeHdtCore.Rflags] & Rf);
        Assert.Equal(ResumeIp, rig.Miscs().Last());
    }

    [Fact]
    public async Task Execute_StopOnIt_SetsRf_TheNextResumeIsAtIp()
    {
        var rig = await SessionRig.OpenAsync();
        var breakpoint = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);
        rig.Core.Srb[SessionRig.Dr6] = 0xFFFF_0FF1;
        rig.Model.HaltAfter(5);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.Same(breakpoint, stop?.Hit);
        Assert.Equal(Rf, rig.Core.Gpr[FakeHdtCore.Rflags] & Rf);

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(ResumeIp, rig.Miscs().Last());
    }

    [Fact]
    public async Task Watch_StopOnIt_NoRf()
    {
        var rig = await SessionRig.OpenAsync();
        var watch = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, 0x2000, 4, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);
        rig.Core.Srb[SessionRig.Dr6] = 0xFFFF_0FF1;
        rig.Model.HaltAfter(5);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.Same(watch, stop?.Hit);
        Assert.Equal(0UL, rig.Core.Gpr[FakeHdtCore.Rflags] & Rf);
    }

    [Fact]
    public async Task Watch_Resume_NoRf()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, 0x1000, 4, ct: Ct);

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(0UL, rig.Core.Gpr[FakeHdtCore.Rflags] & Rf);
        Assert.Equal(ResumeIp, rig.Miscs().Last());
    }

    // a breakpoint microseconds ahead stops the CPU before the resume sees it run: the first poll of the watcher takes it
    [Fact]
    public async Task ImmediateStop_TheWatcherReportsTheHit()
    {
        var rig = await SessionRig.OpenAsync();
        var breakpoint = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);
        rig.Model.Resumed = (model, _) =>
        {
            rig.Core.Srb[SessionRig.Dr6] = 0xFFFF_0FF1;
            rig.Core.Gpr[FakeHdtCore.Rip] = 0x1000;
            model.HaltAfter(0);
        };

        await rig.Session.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.NotNull(stop);
        Assert.Same(breakpoint, stop.Hit);
        Assert.Equal(0x1000UL, stop.At.Ip);
        Assert.Equal(1, breakpoint.Reported);
        Assert.Equal(0xFFFF_0FF0UL, rig.Core.Srb[SessionRig.Dr6]);
    }

    [Fact]
    public async Task WaitStopped_ReportsTheHitOfItsSlot()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);
        var second = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, 0x2000, 4, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);

        rig.Core.Srb[SessionRig.Dr6] = 0xFFFF_0FF2;
        rig.Model.HaltAfter(5);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.NotNull(stop);
        Assert.Same(second, stop.Hit);
    }

    [Fact]
    public async Task NoBit_HitIsNull()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);

        rig.Model.HaltAfter(5);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.NotNull(stop);
        Assert.Null(stop.Hit);
    }

    [Fact]
    public async Task Halt_OnAStoppedCpu_ReportsTheHit()
    {
        var rig = await SessionRig.OpenAsync();
        var breakpoint = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);
        rig.Core.Srb[SessionRig.Dr6] = 0xFFFF_0FF1;
        rig.Model.HaltAfter(0);

        var found = await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(RunState.Halted, found);
        Assert.Same(breakpoint, rig.Session.Run.LastStop?.Hit);
        Assert.Equal(0xFFFF_0FF0UL, rig.Core.Srb[SessionRig.Dr6]);
    }
}
