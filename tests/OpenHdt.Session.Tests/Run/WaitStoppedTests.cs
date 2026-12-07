namespace OpenHdt.Session.Tests.Run;

/// <summary>Waiting for a running CPU to stop by itself.</summary>
public sealed class WaitStoppedTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Halted_StopAtOnce()
    {
        var rig = await SessionRig.OpenAsync();

        Assert.NotNull(await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(1), Ct));
    }

    [Fact]
    public async Task StopsByItself_TheStop()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Run.ResumeAsync(Ct);
        rig.Model.HaltAfter(5);

        Assert.NotNull(await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct));
        Assert.True(rig.Model.IsHalted);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task KeepsRunning_NullAfterTheTimeout()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Null(await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromMilliseconds(50), Ct));
        Assert.False(rig.Model.IsHalted);
    }

    [Fact]
    public async Task Cancel_Throws()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Run.ResumeAsync(Ct);
        using var cancel = new CancellationTokenSource(TimeSpan.FromMilliseconds(50));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            async () => await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(30), cancel.Token));
    }
}
