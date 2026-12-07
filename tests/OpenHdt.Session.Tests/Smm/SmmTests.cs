using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Run;

namespace OpenHdt.Session.Tests.Smm;

/// <summary>
/// SMM by SMI and RSM; RSM outside SMM is refused by the service. Leaving SMM is a resume: the other cores go too, the
/// stop is forgotten, software breakpoints go in, the watch starts.
/// </summary>
public sealed class SmmTests
{
    private const int ResumeIp = 0;
    private const int Smi = 3;
    private const int Rsm = 4;
    private const int Resume = 6;
    private const ulong InSmm = 0x4;
    private const uint Core0Mask = 0x1;
    private const uint Core1Mask = 0x2;
    private const uint At = 0x1000;
    private const byte Code = 0x90;
    private const byte Int3 = 0xCC;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Enter_SmiThenHalt_TheCpuIsInSmm()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Model.Resumed = (m, code) => m.Cores[0].Msr[SessionRig.DebugStatus] = code == Smi ? InSmm : 0;

        await rig.Session.Smm.EnterAsync(ct: Ct);

        Assert.True(rig.Model.IsHalted);
        Assert.True((await rig.Session.Mode.ReadAsync(ct: Ct)).Smm);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Enter_NotInSmmAfterwards_Throws_TheCpuStaysHalted()
    {
        var rig = await SessionRig.OpenAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await rig.Session.Smm.EnterAsync(ct: Ct));

        Assert.True(rig.Model.IsHalted);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Leave_InSmm_SendsRsm()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[SessionRig.DebugStatus] = InSmm;
        int resumedWith = -1;
        rig.Model.Resumed = (_, code) => resumedWith = code;

        await rig.Session.Smm.LeaveAsync(ct: Ct);

        Assert.Equal(Rsm, resumedWith);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Leave_NotInSmm_IsRefused_NoRsm()
    {
        var rig = await SessionRig.OpenAsync();
        int resumedWith = -1;
        rig.Model.Resumed = (_, code) => resumedWith = code;

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await rig.Session.Smm.LeaveAsync(ct: Ct));

        Assert.Equal(-1, resumedWith);
        Assert.True(rig.Model.IsHalted);
    }

    [Fact]
    public async Task Leave_OneCoreOfTwo_TheOtherGetsResume_Core0Last_EveryCoreRuns()
    {
        var rig = await OpenK8Async();
        rig.Model.Cores[0].Msr[SessionRig.DebugStatus] = InSmm;
        int before = rig.Model.Commands.Count;

        await rig.Session.Smm.LeaveAsync(ct: Ct);

        var lets = rig.Model.Commands.Skip(before).Where(c => c.Code == 0xF && c.Executed).ToArray();
        Assert.Equal([(Resume, Core1Mask), (Rsm, Core0Mask)], lets.Select(c => ((int)c.Value, c.CoreMask)));
        Assert.False(rig.Model.IsHalted);
        Assert.Equal(RunState.Running, await rig.Session.Run.ReadStateAsync(Ct));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Leave_EveryCoreInSmm_RsmToEach_Core0Last_NoResume()
    {
        var rig = await OpenK8Async();
        foreach (var core in rig.Model.Cores)
            core.Msr[SessionRig.DebugStatus] = InSmm;

        int before = rig.Model.Commands.Count;

        await rig.Session.Smm.LeaveAsync(CoreSelection.All, Ct);

        var lets = rig.Model.Commands.Skip(before).Where(c => c.Code == 0xF && c.Executed).ToArray();
        Assert.Equal([(Rsm, Core1Mask), (Rsm, Core0Mask)], lets.Select(c => ((int)c.Value, c.CoreMask)));
        Assert.False(rig.Model.IsHalted);
    }

    [Fact]
    public async Task Leave_AfterAGprWrite_TheOthersGetResumeIp()
    {
        var rig = await OpenK8Async();
        rig.Model.Cores[0].Msr[SessionRig.DebugStatus] = InSmm;
        await rig.Session.Registers.WriteGprAsync("rAX", BitString.FromUInt128(0x1234, 64), CoreSelection.Single(1), Ct);
        int before = rig.Model.Commands.Count;

        await rig.Session.Smm.LeaveAsync(ct: Ct);

        var lets = rig.Model.Commands.Skip(before).Where(c => c.Code == 0xF && c.Executed).ToArray();
        Assert.Equal([(ResumeIp, Core1Mask), (Rsm, Core0Mask)], lets.Select(c => ((int)c.Value, c.CoreMask)));
    }

    [Fact]
    public async Task Leave_ForgetsTheStopBeforeSmm()
    {
        var rig = await SessionRig.OpenAsync();
        // a halted CPU found by halt: the stop is kept
        await rig.Session.Run.HaltAsync(Ct);
        Assert.NotNull(rig.Session.Run.LastStop);
        rig.Core.Msr[SessionRig.DebugStatus] = InSmm;

        await rig.Session.Smm.LeaveAsync(ct: Ct);

        Assert.Null(rig.Session.Run.LastStop);
        Assert.Null(await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromMilliseconds(50), Ct));
        Assert.Equal(RunState.Running, await rig.Session.Run.ReadStateAsync(Ct));
    }

    [Fact]
    public async Task Leave_WritesTheSoftwareBreakpoints_TheWatchSeesTheStopOnOne()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Model.Memory[At] = Code;
        var point = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);
        rig.Core.Msr[SessionRig.DebugStatus] = InSmm;
        byte? seen = null;
        rig.Model.Resumed = (model, code) =>
        {
            if (code != Rsm)
                return;

            seen = model.Memory[At];
            model.Cores[0].Msr[SessionRig.DebugStatus] = 0;
            model.Cores[0].Gpr[FakeHdtCore.Rip] = At;
            model.HaltAfter(5);
        };

        await rig.Session.Smm.LeaveAsync(ct: Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.Equal(Int3, seen);
        Assert.NotNull(stop);
        Assert.Same(point, stop.Hit);
        Assert.Equal(Code, rig.Model.Memory[At]);
        Assert.Empty(rig.Model.Violations);
    }

    private static Task<SessionRig> OpenK8Async() =>
        SessionRig.OpenAsync(SessionRig.K8Set(), family: 8, frame: 78, cores: 2);
}
