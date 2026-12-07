using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Pipeline;

namespace OpenHdt.Hdt.Tests.Pipeline;

/// <summary>The batch as data: items in order, arguments checked when added; running is the link's.</summary>
public sealed class HdtBatchTests
{
    [Fact]
    public void Items_KeepTheirOrder()
    {
        var batch = new HdtBatch(new Frame78Codec());

        batch.Resync();
        batch.DebugRequest(true);
        var ready = batch.ReadDebugReady();
        batch.Enter();
        var command = batch.Command(HdtCommandCode.ReadGpr, 1, CoreSelection.Single(1), HdtAnswer.WaitReady);
        batch.Idle(TimeSpan.FromMicroseconds(5));
        batch.Leave();

        Assert.Collection(batch.Items,
            i => Assert.IsType<HdtResync>(i),
            i => Assert.True(Assert.IsType<HdtDebugRequest>(i).Asserted),
            i => Assert.Same(ready, i),
            i => Assert.IsType<HdtEnter>(i),
            i => Assert.Same(command, i),
            i => Assert.Equal(TimeSpan.FromMicroseconds(5), Assert.IsType<HdtIdle>(i).Duration),
            i => Assert.IsType<HdtLeave>(i));
        Assert.Equal((HdtCommandCode.ReadGpr, 1UL, CoreSelection.Single(1), HdtAnswer.WaitReady),
            (command.Command, command.Value, command.Cores, command.Answer));
    }

    [Fact]
    public void Command_IsCheckedAgainstTheCodec()
    {
        var batch = new HdtBatch(new Frame38Codec());

        Assert.Throws<ArgumentOutOfRangeException>(() => batch.Command((HdtCommandCode)0x10, 0));
        Assert.Throws<ArgumentException>(() => batch.Command(HdtCommandCode.ReadGpr, 0, CoreSelection.Single(1)));
        Assert.Empty(batch.Items);
    }

    [Fact]
    public void ABatchNeedsACodec()
    {
        Assert.Throws<ArgumentNullException>(() => new HdtBatch(null!));
    }

    [Fact]
    public void Idle_MustBePositive()
    {
        var batch = new HdtBatch(new Frame38Codec());

        Assert.Throws<ArgumentOutOfRangeException>(() => batch.Idle(TimeSpan.Zero));
        Assert.Throws<ArgumentOutOfRangeException>(() => batch.Idle(TimeSpan.FromTicks(-1)));
    }

    [Fact]
    public void Results_AreReadableOnlyOnceSet()
    {
        var batch = new HdtBatch(new Frame38Codec());
        var read = batch.Command(HdtCommandCode.ReadGpr, 0);
        var ready = batch.ReadDebugReady();

        Assert.Throws<InvalidOperationException>(() => read.Response);
        Assert.Throws<InvalidOperationException>(() => ready.Level);

        read.SetResponse(new HdtResponse(true, 0x42, 0x01));
        ready.SetLevel(true);

        Assert.Equal(0x42UL, read.Data);
        Assert.True(ready.Level);
    }

    [Fact]
    public void AfterExecution_NothingCanBeAdded()
    {
        var batch = new HdtBatch(new Frame38Codec());
        batch.Command(HdtCommandCode.ReadGpr, 0);

        batch.MarkExecuted();

        Assert.True(batch.IsExecuted);
        Assert.Throws<InvalidOperationException>(() => batch.Command(HdtCommandCode.ReadGpr, 0));
        Assert.Throws<InvalidOperationException>(() => batch.Resync());
        Assert.Single(batch.Items);
    }
}
