using OpenHdt.Bits;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.Tap;

namespace OpenHdt.Jtag.Tests.Queue;

public sealed class ScanCommandTests
{
    [Fact]
    public void TdiIsTheStringThatWasQueued()
    {
        var tdi = BitString.FromUInt128(0x3412, 16);
        var scan = new JtagQueue().ScanDr(tdi);

        Assert.Equal(tdi, scan.Tdi);
        Assert.Equal(16, scan.Bits);
    }

    [Fact]
    public void ScanDescribesItself()
    {
        var scan = new JtagQueue().ScanIr(BitString.AllOnes(6), readTdo: true, end: TapState.PauseIr);

        Assert.Equal(ScanRegister.Ir, scan.Register);
        Assert.Equal(6, scan.Bits);
        Assert.True(scan.ReadTdo);
        Assert.Equal(TapState.PauseIr, scan.EndState);
    }

    [Fact]
    public void TdoBufferHasRoomForEveryBitWhenTdoIsRequested()
    {
        var queue = new JtagQueue();

        Assert.Equal(38, queue.ScanDr(BitString.AllZeros(38), readTdo: true).TdoBuffer!.Length);
        Assert.Null(queue.ScanDr(BitString.AllZeros(38)).TdoBuffer);
    }

    [Fact]
    public void TdoCannotBeReadBeforeExecution()
    {
        var scan = new JtagQueue().ScanDr(BitString.AllZeros(8), readTdo: true);

        Assert.Throws<InvalidOperationException>(() => scan.Tdo);
    }

    [Fact]
    public void TdoCannotBeReadWhenItWasNotRequested()
    {
        var queue = new JtagQueue();
        var scan = queue.ScanDr(BitString.AllZeros(8));
        queue.MarkExecuted();

        Assert.Throws<InvalidOperationException>(() => scan.Tdo);
    }

    [Fact]
    public void TdoIsWhatTheExecutorPutIntoTheBuffer()
    {
        var queue = new JtagQueue();
        var scan = queue.ScanDr(BitString.AllZeros(16), readTdo: true);

        scan.TdoBuffer!.Write(0, [0xA5, 0x5A], 16);
        queue.MarkExecuted();

        Assert.Equal(BitString.Parse("16: A5 5A"), scan.Tdo);
    }
}
