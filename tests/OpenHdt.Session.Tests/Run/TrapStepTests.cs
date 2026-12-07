using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Breakpoints;

namespace OpenHdt.Session.Tests.Run;

/// <summary>
/// The step after #DB on K8: by TF, since SINGLE_STEP lets the CPU go there [H]; after a halt by DBREQ# and on K7 by
/// SINGLE_STEP. The model plays the step by TF: on RESUME_IP with TF set it moves rIP and halts with DR6.BS.
/// </summary>
public sealed class TrapStepTests
{
    private const int ResumeIp = 0;
    private const int SingleStep = 5;
    private const ulong Tf = 1UL << 8;
    private const ulong Bs = 1UL << 14;
    private const ulong StatusClear = 0xFFFF_0FF0;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task K8_AfterAStopByItself_StepsByTf()
    {
        var rig = await OpenK8Async();
        await StopByItselfAsync(rig);
        ulong? hdtDebugDuringTheStep = null;
        PlayTrapStep(rig, onStep: model => hdtDebugDuringTheStep = model.Cores[0].Msr.GetValueOrDefault(SessionRig.HdtCfg) & 1);
        int miscs = rig.Miscs().Count();

        await rig.Session.Run.StepAsync(1, ct: Ct);

        var since = rig.Miscs().Skip(miscs).ToArray();
        Assert.DoesNotContain(SingleStep, since);
        Assert.Contains(ResumeIp, since);
        Assert.Equal(0x1001UL, rig.Core.Gpr[FakeHdtCore.Rip]);
        Assert.Equal(0UL, rig.Core.Gpr[FakeHdtCore.Rflags] & Tf);
        Assert.Equal(StatusClear, rig.Core.Srb[SessionRig.Dr6]);
        Assert.Equal(1UL, hdtDebugDuringTheStep);
        Assert.Equal(0UL, rig.Core.Msr[SessionRig.HdtCfg] & 1);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task K8_TwoStepsAfterAStop_BothByTf()
    {
        var rig = await OpenK8Async();
        await StopByItselfAsync(rig);
        PlayTrapStep(rig);
        int miscs = rig.Miscs().Count();

        await rig.Session.Run.StepAsync(2, ct: Ct);

        Assert.DoesNotContain(SingleStep, rig.Miscs().Skip(miscs));
        Assert.Equal(0x1002UL, rig.Core.Gpr[FakeHdtCore.Rip]);
    }

    [Fact]
    public async Task K8_AfterAHalt_SingleStep()
    {
        var rig = await OpenK8Async(startHalted: false);
        await rig.Session.Run.HaltAsync(Ct);
        rig.Model.Stepped = model => model.Cores[0].Gpr[FakeHdtCore.Rip] += 1;
        int miscs = rig.Miscs().Count();

        await rig.Session.Run.StepAsync(1, ct: Ct);

        Assert.Contains(SingleStep, rig.Miscs().Skip(miscs));
    }

    [Fact]
    public async Task K7_AfterAStopByItself_SingleStep()
    {
        var rig = await SessionRig.OpenAsync();
        await StopByItselfAsync(rig);
        rig.Model.Stepped = model => model.Cores[0].Gpr[FakeHdtCore.Rip] += 1;
        int miscs = rig.Miscs().Count();

        await rig.Session.Run.StepAsync(1, ct: Ct);

        Assert.Contains(SingleStep, rig.Miscs().Skip(miscs));
    }

    // the TF of a step went to the stack of the program by PUSHF and came back by POPF: the stop is nobody's
    [Fact]
    public async Task K8_StrayTf_IsLetRunOn()
    {
        var rig = await OpenK8Async();
        int resumes = 0;
        rig.Model.Resumed = (model, _) =>
        {
            var core = model.Cores[0];
            if (++resumes == 1)
            {
                core.Gpr[FakeHdtCore.Rflags] |= Tf;
                core.Srb[SessionRig.Dr6] = StatusClear | Bs;
            }
            else
            {
                core.Gpr[FakeHdtCore.Rip] = 0x2222;
            }

            model.HaltAfter(3);
        };

        await rig.Session.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.NotNull(stop);
        Assert.Equal(0x2222UL, stop.At.Ip);
        Assert.Equal(2, resumes);
        Assert.Equal(0UL, rig.Core.Gpr[FakeHdtCore.Rflags] & Tf);
        Assert.Equal(StatusClear, rig.Core.Srb[SessionRig.Dr6]);
    }

    [Fact]
    public async Task K8_NoStopAfterTf_HaltedAndReported()
    {
        var rig = await OpenK8Async();
        await StopByItselfAsync(rig);
        rig.Model.Resumed = null;

        var error = await Assert.ThrowsAsync<HdtException>(async () => await rig.Session.Run.StepAsync(1, ct: Ct));

        Assert.Equal(HdtError.StepTimeout, error.Error);
        Assert.True(rig.Model.IsHalted);
        Assert.Equal(0UL, rig.Core.Gpr[FakeHdtCore.Rflags] & Tf);
    }

    [Fact]
    public async Task K8_ResumeFromASoftwareBreakpoint_StepsOverItByTf()
    {
        var rig = await OpenK8Async();
        rig.Model.Memory[0x1000] = 0x90;
        var point = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, 0x1000, ct: Ct);
        await StopByItselfAsync(rig);
        int resumes = 0;
        rig.Model.Resumed = (model, _) =>
        {
            var core = model.Cores[0];
            // the step by TF, then the run that ends on the breakpoint again
            if (++resumes == 1)
            {
                core.Gpr[FakeHdtCore.Rip] += 1;
                core.Srb[SessionRig.Dr6] = StatusClear | Bs;
            }
            else
            {
                core.Gpr[FakeHdtCore.Rip] = 0x1000;
            }

            model.HaltAfter(3);
        };
        int miscs = rig.Miscs().Count();

        await rig.Session.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.DoesNotContain(SingleStep, rig.Miscs().Skip(miscs));
        Assert.NotNull(stop);
        Assert.Same(point, stop.Hit);
        Assert.Equal(0x90, rig.Model.Memory[0x1000]);
    }

    private static Task<SessionRig> OpenK8Async(bool startHalted = true) =>
        SessionRig.OpenAsync(SessionRig.K8Set(), startHalted, family: 8, frame: 78);

    // the CPU at 1000 stops by itself after a resume, as on a breakpoint
    private static async Task StopByItselfAsync(SessionRig rig)
    {
        rig.Model.Resumed = (model, _) =>
        {
            model.Cores[0].Gpr[FakeHdtCore.Rip] = 0x1000;
            model.HaltAfter(3);
        };
        await rig.Session.Run.ResumeAsync(Ct);
        Assert.NotNull(await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct));
    }

    private static void PlayTrapStep(SessionRig rig, Action<FakeHdtCpu>? onStep = null) =>
        rig.Model.Resumed = (model, code) =>
        {
            var core = model.Cores[0];
            if (code != ResumeIp || (core.Gpr[FakeHdtCore.Rflags] & Tf) == 0)
                return;

            onStep?.Invoke(model);
            core.Gpr[FakeHdtCore.Rip] += 1;
            core.Srb[SessionRig.Dr6] = StatusClear | Bs;
            model.HaltAfter(3);
        };
}
