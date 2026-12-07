using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Run;

namespace OpenHdt.Session.Tests.Breakpoints;

/// <summary>
/// The condition on the value, checked by the debugger after the stop: every resume the model writes the next
/// value to the watched address and stops a few DBRDY reads later with B0 set. Paging is off: linear is physical.
/// </summary>
public sealed class ConditionTests
{
    private const uint Watched = 0x1000;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Equal_TheStopsBeforeItAreSkipped()
    {
        var rig = await SessionRig.OpenAsync();
        var watch = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, Watched, 1, new ValueCondition(2), ct: Ct);
        Writes(rig, 1, 2);

        await rig.Session.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.NotNull(stop);
        Assert.Same(watch, stop.Hit);
        Assert.Equal(2UL, rig.Model.ReadMemory(Watched, 1));
        Assert.Equal(1, watch.Skipped);
        Assert.Equal(1, watch.Reported);
    }

    // a two-byte write whose low byte is 55, then one whose low byte is 56: only the second differs under the mask
    [Fact]
    public async Task NotEqual_UnderTheMask()
    {
        var rig = await SessionRig.OpenAsync();
        var watch = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, Watched, 2, new ValueCondition(0x55, 0xFF, NotEqual: true), ct: Ct);
        Writes(rig, 0x1155, 0x1156);

        await rig.Session.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.NotNull(stop);
        Assert.Equal(0x1156UL, rig.Model.ReadMemory(Watched, 2));
        Assert.Equal(1, watch.Skipped);
    }

    [Fact]
    public async Task TheValueIsReadWithoutWbinvd()
    {
        // the CPU has just written the value into its cache, which DRAM write-back sees: nothing is flushed
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, Watched, 1, new ValueCondition(2), ct: Ct);
        Writes(rig, 2);

        await rig.Session.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.NotNull(stop);
        Assert.DoesNotContain(rig.Model.Commands, c => c.Executed && c.Code == 0xF && c.Value == 9);
    }

    [Fact]
    public async Task NeverHolds_NothingComesOut()
    {
        var rig = await SessionRig.OpenAsync();
        var watch = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Access, Watched, 4, new ValueCondition(0xFFFF_FFFF), ct: Ct);
        Writes(rig, 0);

        await rig.Session.Run.ResumeAsync(Ct);

        // the model stops after five polls, and a poll of 5 ms sleeps up to a timer tick of Windows (about 15 ms):
        // wait for the first skipped stop, not for a fixed time
        while (watch.Skipped == 0)
            await Task.Delay(1, Ct);

        Assert.Null(await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromMilliseconds(50), Ct));
        Assert.Equal(0, watch.Reported);
    }

    // the watcher lets the CPU run after every skipped stop; a halt in the middle of that must leave it halted
    [Fact]
    public async Task Halt_WhileStopsAreSkipped_LeavesTheCpuHalted()
    {
        var rig = await SessionRig.OpenAsync();
        var watch = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, Watched, 1, new ValueCondition(0xFF), ct: Ct);
        Writes(rig, 0);
        await rig.Session.Run.ResumeAsync(Ct);
        while (watch.Skipped < 3)
            await Task.Delay(1, Ct);

        await rig.Session.Run.HaltAsync(Ct);
        await Task.Delay(30, Ct);

        Assert.True(rig.Model.IsHalted);
        Assert.Equal(RunState.Halted, await rig.Session.Run.ReadStateAsync(Ct));
        Assert.Empty(rig.Model.Violations);
    }

    // every resume writes the next value (the last one again when they run out) and stops on B0
    private static void Writes(SessionRig rig, params ulong[] values)
    {
        int next = 0;
        rig.Model.Resumed = (model, _) =>
        {
            ulong value = values[Math.Min(next++, values.Length - 1)];
            model.WriteMemory(Watched, BitConverter.GetBytes(value));
            rig.Core.Srb[SessionRig.Dr6] = 0xFFFF_0FF1;
            model.HaltAfter(5);
        };
    }
}
