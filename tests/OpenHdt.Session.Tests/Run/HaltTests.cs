using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Run;

namespace OpenHdt.Session.Tests.Run;

/// <summary>A halt tells a running CPU from a halted one and from one that left HDT by itself.</summary>
public sealed class HaltTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Halted_NothingToStop_TheStopIsKept()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.CsSelector] = 0xF000;
        rig.Core.Gpr[FakeHdtCore.Rip] = 0xE858;

        var found = await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(RunState.Halted, found);
        Assert.Equal(new StopResult(new CodeAddress(0xF000, 0xE858), null), rig.Session.Run.LastStop);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Running_IsStopped()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Run.ResumeAsync(Ct);

        var found = await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(RunState.Running, found);
        Assert.Null(rig.Session.Run.LastStop);
        Assert.True(rig.Model.IsHalted);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task LeftHdtByItself_IsTakenAgain_AndSaysSo()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Model.LeaveHdt();

        var found = await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(RunState.LeftHdt, found);
        Assert.Equal(RunState.Halted, await rig.Session.Run.ReadStateAsync(Ct));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task StoppedByItselfWhileWatched_HaltFindsItHalted_TheStopStays()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Run.ResumeAsync(Ct);
        rig.Model.HaltAfter(5);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        var found = await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(RunState.Halted, found);
        Assert.NotNull(stop);
        Assert.Same(stop, rig.Session.Run.LastStop);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task State_RunningHaltedLeftHdt()
    {
        var rig = await SessionRig.OpenAsync();

        Assert.Equal(RunState.Halted, await rig.Session.Run.ReadStateAsync(Ct));

        rig.Model.LeaveHdt();

        Assert.Equal(RunState.LeftHdt, await rig.Session.Run.ReadStateAsync(Ct));

        // seen once: the link takes the CPU for running from now on
        Assert.Equal(RunState.Running, await rig.Session.Run.ReadStateAsync(Ct));
    }
}
