using OpenHdt.Bits;
using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Run;

namespace OpenHdt.Session.Tests.Cores;

/// <summary>
/// A dual core K8: the mask of the cores in every method, core 0 by default; all cores stand or all run. The model plays
/// DBRDY as on BH_E4/E9: high while any core is in HDT; a resume or a step by the mask of one core moves only it [H].
/// </summary>
public sealed class CoreTests
{
    private const int Resume = 6;
    private const int ResumeIp = 0;
    private const int SingleStep = 5;
    private const int Smi = 3;
    private const int Rsm = 4;
    private const ulong InSmm = 0x4;
    private const ulong Tf = 1UL << 8;
    private const ulong Bs = 1UL << 14;
    private const ulong B0 = 1;
    private const ulong StatusClear = 0xFFFF_0FF0;
    // the model records a broadcast as the mask of its cores
    private const uint Every = 0x3;
    private const uint One = 0x2;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static CoreSelection Core1 => CoreSelection.Single(1);

    [Fact]
    public async Task CoreCount_K8ByCmpCap_K7One()
    {
        var k8 = await OpenAsync();
        var k7 = await SessionRig.OpenAsync();

        Assert.Equal(2, await k8.Session.ReadCoreCountAsync(Ct));
        Assert.Equal(1, await k7.Session.ReadCoreCountAsync(Ct));
    }

    [Fact]
    public async Task Registers_Core1_ItsOwn_Core0ByDefault()
    {
        var rig = await OpenAsync();
        rig.Model.Cores[0].Gpr[FakeHdtCore.Rip] = 0x1000;
        rig.Model.Cores[1].Gpr[FakeHdtCore.Rip] = 0x2000;

        Assert.Equal(0x1000UL, (await rig.Session.Registers.ReadGprAsync("rIP", ct: Ct)).ToUInt64());
        Assert.Equal(0x2000UL, (await rig.Session.Registers.ReadGprAsync("rIP", Core1, Ct)).ToUInt64());
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Read_OfAll_IsRefused_WriteToAll_GoesToEvery()
    {
        var rig = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentException>(async () => await rig.Session.Registers.ReadGprAsync("rAX", CoreSelection.All, Ct));

        await rig.Session.Registers.WriteGprAsync("rAX", BitString.FromUInt128(0x55, 64), CoreSelection.All, Ct);

        Assert.Equal(0x55UL, rig.Model.Cores[0].Gpr[0]);
        Assert.Equal(0x55UL, rig.Model.Cores[1].Gpr[0]);
    }

    [Fact]
    public async Task ACoreTheCpuDoesNotHave_IsRefused()
    {
        var k8 = await OpenAsync();
        var k7 = await SessionRig.OpenAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await k8.Session.Registers.ReadGprAsync("rAX", CoreSelection.Single(2), Ct));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await k7.Session.Registers.ReadGprAsync("rAX", Core1, Ct));
    }

    [Fact]
    public async Task Breakpoint_ByDefault_OnEveryCore_OneSlot()
    {
        var rig = await OpenAsync();

        var point = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);

        Assert.Equal(CoreSelection.All, point.Cores);
        Assert.Equal(0, point.Slot);
        foreach (var core in rig.Model.Cores)
        {
            Assert.Equal(0x402UL, core.Srb[SessionRig.Dr7]);
            Assert.Equal(0x1000UL, core.Srb[SessionRig.DrSrb(0)]);
            Assert.Equal(1UL, core.Msr[SessionRig.HdtCfg] & 1);
        }
    }

    [Fact]
    public async Task Breakpoint_OnCore1_OnlyThere_Core0KeepsItsSlot()
    {
        var rig = await OpenAsync();

        var one = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x2000, cores: Core1, ct: Ct);
        var zero = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, cores: CoreSelection.Single(0), ct: Ct);
        var both = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x3000, ct: Ct);

        Assert.Equal(0, one.Slot);
        Assert.Equal(0, zero.Slot);
        Assert.Equal(1, both.Slot);
        Assert.Equal(0x2000UL, rig.Model.Cores[1].Srb[SessionRig.DrSrb(0)]);
        Assert.Equal(0x1000UL, rig.Model.Cores[0].Srb[SessionRig.DrSrb(0)]);

        await rig.Session.Breakpoints.ClearAsync(BreakpointKind.Execute, 0x2000, Ct);
        await rig.Session.Breakpoints.ClearAsync(BreakpointKind.Execute, 0x3000, Ct);

        Assert.Equal(0UL, rig.Model.Cores[1].Msr[SessionRig.HdtCfg] & 1);
        Assert.Equal(1UL, rig.Model.Cores[0].Msr[SessionRig.HdtCfg] & 1);
    }

    [Fact]
    public async Task Software_HdtDebugOnEveryCore()
    {
        var rig = await OpenAsync();
        rig.Model.Memory[0x1000] = 0x90;

        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, 0x1000, ct: Ct);

        Assert.All(rig.Model.Cores, core => Assert.Equal(1UL, core.Msr[SessionRig.HdtCfg] & 1));
    }

    // a breakpoint of core 1 stops core 1 only [H]: the session halts core 0 by DBREQ# and names core 1
    [Fact]
    public async Task StopOnCore1_TheOtherIsHaltedToo_TheStopNamesCore1()
    {
        var rig = await OpenAsync();
        var point = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x2000, ct: Ct);
        rig.Model.Resumed = (model, _) =>
        {
            model.Cores[1].Gpr[FakeHdtCore.Rip] = 0x2000;
            model.Cores[1].Srb[SessionRig.Dr6] = StatusClear | B0;
            model.HaltAfter(3, core: 1);
        };

        await rig.Session.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.NotNull(stop);
        Assert.Same(point, stop.Hit);
        Assert.Equal(1, stop.Core);
        Assert.Equal(0x2000UL, stop.At.Ip);
        Assert.All(rig.Model.Cores, core => Assert.True(core.IsHalted));
        Assert.Equal(StatusClear, rig.Model.Cores[1].Srb[SessionRig.Dr6]);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Halt_OneCoreRunning_HaltsIt()
    {
        var rig = await OpenAsync(startHalted: false);
        rig.Model.HaltAfter(0, core: 0);

        await rig.Session.Run.HaltAsync(Ct);

        Assert.All(rig.Model.Cores, core => Assert.True(core.IsHalted));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Resume_AfterAWriteToCore1_ResumeIpToEveryCore()
    {
        var rig = await OpenAsync();
        await rig.Session.Registers.WriteGprAsync("rAX", BitString.FromUInt128(1, 64), Core1, Ct);
        int before = rig.Model.Commands.Count;

        await rig.Session.Run.ResumeAsync(Ct);

        var resume = rig.Model.Commands.Skip(before).Last(c => c.Code == 0xF);
        Assert.Equal(ResumeIp, (int)resume.Value);
        Assert.Equal(Every, resume.CoreMask);
    }

    [Fact]
    public async Task Resume_NothingWritten_Resume()
    {
        var rig = await OpenAsync();
        int before = rig.Model.Commands.Count;

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(Resume, (int)rig.Model.Commands.Skip(before).Last(c => c.Code == 0xF).Value);
    }

    [Fact]
    public async Task Step_Core1ByTf_Core0Stays()
    {
        var rig = await OpenAsync();
        rig.Model.Cores[0].Gpr[FakeHdtCore.Rip] = 0x1000;
        rig.Model.Cores[1].Gpr[FakeHdtCore.Rip] = 0x2000;
        uint? mask = null;
        rig.Model.Resumed = (model, code) =>
        {
            var core = model.Cores[1];
            if (code != ResumeIp || (core.Gpr[FakeHdtCore.Rflags] & Tf) == 0)
                return;

            mask = model.Commands[^1].CoreMask;
            core.Gpr[FakeHdtCore.Rip] += 1;
            core.Srb[SessionRig.Dr6] = StatusClear | Bs;
            model.HaltAfter(0, core: 1);
        };

        await rig.Session.Run.StepAsync(1, Core1, Ct);

        Assert.Equal(One, mask);
        Assert.Equal(0x2001UL, rig.Model.Cores[1].Gpr[FakeHdtCore.Rip]);
        Assert.Equal(0x1000UL, rig.Model.Cores[0].Gpr[FakeHdtCore.Rip]);
        Assert.Equal(0UL, rig.Model.Cores[1].Gpr[FakeHdtCore.Rflags] & Tf);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Step_AfterAHalt_SingleStepOfCore1()
    {
        var rig = await OpenAsync(startHalted: false);
        await rig.Session.Run.HaltAsync(Ct);

        await rig.Session.Run.StepAsync(1, Core1, Ct);

        Assert.Contains(SingleStep, rig.Miscs());
        Assert.Equal(One, rig.Model.StepMask);
        Assert.Empty(rig.Model.Violations);
    }

    // DBRDY is high all along for the halted core 1 [H]: the step waits for the answer of core 0 itself
    [Fact]
    public async Task Step_Core0ByTf_BackLate_WaitsForItsAnswer()
    {
        var rig = await OpenAsync();
        rig.Model.Cores[0].Gpr[FakeHdtCore.Rip] = 0x1000;
        PlayTrapStep(rig, core: 0, reads: 5);

        await rig.Session.Run.StepAsync(1, ct: Ct);

        Assert.Equal(0x1001UL, rig.Model.Cores[0].Gpr[FakeHdtCore.Rip]);
        Assert.Equal(0UL, rig.Model.Cores[0].Gpr[FakeHdtCore.Rflags] & Tf);
        Assert.Equal(StatusClear, rig.Model.Cores[0].Srb[SessionRig.Dr6]);
        Assert.Empty(rig.Model.Violations);
    }

    // as on HLT without an interrupt: core 0 does not come back; the session halts the package and agrees with it
    [Fact]
    public async Task Step_Core0ByTf_NeverBack_HaltedByDbreq_NextStepWorks()
    {
        var rig = await OpenAsync();
        rig.Model.Cores[0].Gpr[FakeHdtCore.Rip] = 0x1000;
        rig.Model.Resumed = null;

        var error = await Assert.ThrowsAsync<HdtException>(async () => await rig.Session.Run.StepAsync(1, ct: Ct));

        Assert.Equal(HdtError.StepTimeout, error.Error);
        Assert.All(rig.Model.Cores, core => Assert.True(core.IsHalted));
        Assert.Equal(0UL, rig.Model.Cores[0].Gpr[FakeHdtCore.Rflags] & Tf);
        Assert.Equal(0UL, rig.Model.Cores[0].Msr.GetValueOrDefault(SessionRig.HdtCfg) & 1);
        Assert.Empty(rig.Model.Violations);

        // halted by DBREQ#: the next step is SINGLE_STEP, and it works
        rig.Model.Stepped = model => model.Cores[0].Gpr[FakeHdtCore.Rip] += 1;
        await rig.Session.Run.StepAsync(1, ct: Ct);

        Assert.Equal(0x1001UL, rig.Model.Cores[0].Gpr[FakeHdtCore.Rip]);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Step_Core1BySingleStep_BackLate_WaitsForItsAnswer()
    {
        var rig = await OpenAsync(startHalted: false, stepReads: 5);
        await rig.Session.Run.HaltAsync(Ct);
        rig.Model.Stepped = model => model.Cores[1].Gpr[FakeHdtCore.Rip] += 1;
        ulong before = rig.Model.Cores[1].Gpr[FakeHdtCore.Rip];

        await rig.Session.Run.StepAsync(1, Core1, Ct);

        Assert.Equal(before + 1, rig.Model.Cores[1].Gpr[FakeHdtCore.Rip]);
        Assert.True(rig.Model.Cores[1].IsHalted);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Step_Core1BySingleStep_NeverBack_HaltedByDbreq()
    {
        var rig = await OpenAsync(startHalted: false, stepReads: int.MaxValue);
        await rig.Session.Run.HaltAsync(Ct);

        var error = await Assert.ThrowsAsync<HdtException>(async () => await rig.Session.Run.StepAsync(1, Core1, Ct));

        Assert.Equal(HdtError.StepTimeout, error.Error);
        Assert.All(rig.Model.Cores, core => Assert.True(core.IsHalted));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Step_OfEveryCore_IsRefused()
    {
        var rig = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentException>(async () => await rig.Session.Run.StepAsync(1, CoreSelection.All, Ct));
    }

    [Fact]
    public async Task Smm_EnterCore1_LeaveCore1_RsmByItsMask()
    {
        var rig = await OpenAsync();
        rig.Model.Resumed = (model, code) =>
        {
            if (code == Smi)
                model.Cores[1].Msr[SessionRig.DebugStatus] = InSmm;
        };

        await rig.Session.Smm.EnterAsync(Core1, Ct);

        Assert.True((await rig.Session.Mode.ReadAsync(Core1, Ct)).Smm);
        Assert.False((await rig.Session.Mode.ReadAsync(ct: Ct)).Smm);

        int before = rig.Model.Commands.Count;
        await rig.Session.Smm.LeaveAsync(Core1, Ct);

        var rsm = rig.Model.Commands.Skip(before).Single(c => c.Code == 0xF && c.Value == Rsm);
        Assert.Equal(One, rsm.CoreMask);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Smm_LeaveEvery_OneNotInSmm_NoRsmAtAll()
    {
        var rig = await OpenAsync();
        rig.Model.Cores[0].Msr[SessionRig.DebugStatus] = InSmm;
        int before = rig.Model.Commands.Count;

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await rig.Session.Smm.LeaveAsync(CoreSelection.All, Ct));

        Assert.DoesNotContain(rig.Model.Commands.Skip(before), c => c.Code == 0xF && c.Value == Rsm);
    }

    private static Task<SessionRig> OpenAsync(bool startHalted = true, int stepReads = 1) =>
        SessionRig.OpenAsync(SessionRig.K8Set(), startHalted, family: 8, frame: 78, cores: 2, stepReads: stepReads);

    // the step by TF of one core: on RESUME_IP with TF set it moves rIP and halts with DR6.BS after a few reads of DBRDY
    private static void PlayTrapStep(SessionRig rig, int core, int reads) =>
        rig.Model.Resumed = (model, code) =>
        {
            var stepping = model.Cores[core];
            if (code != ResumeIp || (stepping.Gpr[FakeHdtCore.Rflags] & Tf) == 0)
                return;

            stepping.Gpr[FakeHdtCore.Rip] += 1;
            stepping.Srb[SessionRig.Dr6] = StatusClear | Bs;
            model.HaltAfter(reads, core);
        };
}
