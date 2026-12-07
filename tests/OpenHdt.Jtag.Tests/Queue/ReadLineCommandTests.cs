using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Jtag.Tests.Queue;

public sealed class ReadLineCommandTests
{
    private static readonly LineId Ready = new("READY", LineDirection.Input);

    [Fact]
    public void LevelCannotBeReadBeforeExecution()
    {
        var read = new JtagQueue().ReadLine(Ready);
        read.SetLevel(true);

        Assert.Throws<InvalidOperationException>(() => read.Level);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void LevelIsWhatTheExecutorStored(bool level)
    {
        var queue = new JtagQueue();
        var read = queue.ReadLine(Ready);

        read.SetLevel(level);
        queue.MarkExecuted();

        Assert.Equal(level, read.Level);
    }

    [Fact]
    public void AnOutputCanBeReadBack()
    {
        var read = new JtagQueue().ReadLine(StandardLines.Trst);

        Assert.Equal(StandardLines.Trst, read.Line);
    }
}
