using OpenHdt.Bits;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.Tests.Queue;

public sealed class JtagQueueTests
{
    private static readonly LineId Ready = new("READY", LineDirection.Input);

    [Fact]
    public void CommandsKeepTheOrderTheyWereQueuedIn()
    {
        var queue = new JtagQueue();
        queue.ResetTap();
        queue.ScanIr(BitString.FromUInt128(0x06, 6));
        queue.Idle(4);
        queue.SetLine(StandardLines.Trst, true);
        queue.ReadLine(Ready);
        queue.MoveTo(TapState.PauseDr);

        Assert.Collection(queue.Commands,
            c => Assert.IsType<ResetTapCommand>(c),
            c => Assert.Equal(ScanRegister.Ir, Assert.IsType<ScanCommand>(c).Register),
            c => Assert.Equal(4, Assert.IsType<IdleCommand>(c).Clocks),
            c => Assert.True(Assert.IsType<SetLineCommand>(c).Asserted),
            c => Assert.Equal(Ready, Assert.IsType<ReadLineCommand>(c).Line),
            c => Assert.Equal(TapState.PauseDr, Assert.IsType<MoveCommand>(c).Target));
    }

    [Fact]
    public void ScanNeedsAtLeastOneBit()
    {
        Assert.Throws<ArgumentException>(() => new JtagQueue().ScanDr(BitString.Empty));
        Assert.Throws<ArgumentException>(() => new JtagQueue().ScanIr(default));
    }

    [Theory]
    [InlineData(TapState.Exit1Dr)]
    [InlineData(TapState.UpdateIr)]
    [InlineData(TapState.SelectDrScan)]
    public void ScanAndMoveEndOnlyInStableStates(TapState state)
    {
        var queue = new JtagQueue();

        Assert.Throws<ArgumentException>(() => queue.ScanDr(BitString.AllZeros(8), end: state));
        Assert.Throws<ArgumentException>(() => queue.MoveTo(state));
        Assert.Empty(queue.Commands);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void IdleNeedsAtLeastOneClock(int clocks)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new JtagQueue().Idle(clocks));
    }

    [Fact]
    public void AnInputCannotBeDriven()
    {
        Assert.Throws<ArgumentException>(() => new JtagQueue().SetLine(Ready, true));
    }

    [Fact]
    public void NothingCanBeAddedToAnExecutedQueue()
    {
        var queue = new JtagQueue();
        queue.ResetTap();
        queue.MarkExecuted();

        Assert.Throws<InvalidOperationException>(queue.ResetTap);
    }

    [Fact]
    public void ClearEmptiesTheQueueButCommandsTakenOutKeepTheirResults()
    {
        var queue = new JtagQueue();
        var read = queue.ReadLine(Ready);
        read.SetLevel(true);
        queue.MarkExecuted();

        queue.Clear();
        queue.ResetTap();

        Assert.False(queue.IsExecuted);
        Assert.Single(queue.Commands);
        Assert.True(read.Level);
    }

    [Fact]
    public void MarkExecutedMarksEveryCommand()
    {
        var queue = new JtagQueue();
        queue.ResetTap();
        queue.Idle(1);

        queue.MarkExecuted();

        Assert.True(queue.IsExecuted);
        Assert.All(queue.Commands, c => Assert.True(c.IsExecuted));
    }
}
