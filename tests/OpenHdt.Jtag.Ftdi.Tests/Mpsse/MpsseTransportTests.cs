using OpenHdt.Bits;
using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Ftdi.Device;
using OpenHdt.Jtag.Ftdi.Mpsse;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.SoftTap.Primitives;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Jtag.Testing.Ftdi;

namespace OpenHdt.Jtag.Ftdi.Tests.Mpsse;

public sealed class MpsseTransportTests
{
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(10);

    [Fact]
    public void WithoutAnswersThereIsNoSendImmediate()
    {
        var port = OpenPort();
        var batch = new MpsseBatch();
        batch.Idle(8);

        new MpsseTransport(port, Timeout).Exchange(batch);

        Assert.Equal(new byte[] { 0x8F, 0x00, 0x00 }, Assert.Single(port.Writes));
    }

    [Fact]
    public void WithAnswersSendImmediateEndsTheTransferAndAnswersAreDecoded()
    {
        var port = OpenPort();
        port.Inputs[FtdiPin.AdBus6] = true;
        var queue = new JtagQueue();
        var read = queue.ReadLine(new LineId("DBRDY", LineDirection.Input));
        var batch = new MpsseBatch();
        batch.ReadPin(new PinAssignment(FtdiPin.AdBus6, ActiveLow: false), read);

        new MpsseTransport(port, Timeout).Exchange(batch);
        queue.MarkExecuted();

        Assert.Equal(new byte[] { 0x81, 0x87 }, Assert.Single(port.Writes));
        Assert.True(read.Level);
    }

    [Fact]
    public void AnEmptyBatchSendsNothing()
    {
        var port = OpenPort();

        new MpsseTransport(port, Timeout).Exchange(new MpsseBatch());

        Assert.Empty(port.Writes);
    }

    [Fact]
    public void AShortAnswerFailsAndLeavesTheBuffersClean()
    {
        var port = OpenPort();
        port.AnswerLimit = 1;                       // like the real chip past its limit: no answer at all
        var batch = new MpsseBatch();
        batch.ShiftBytes([0, 0], new BitTarget(new BitStringBuilder(16), 0));

        var e = Assert.Throws<JtagAdapterException>(() => new MpsseTransport(port, Timeout).Exchange(batch));

        Assert.Equal(JtagAdapterError.IoTimeout, e.Error);
        Assert.Equal(0, port.Read(new byte[4], Timeout));
    }

    [Fact]
    public void SynchronizeFindsTheEchoBehindStaleBytes()
    {
        var port = OpenPort();
        port.AddStaleAnswer(0x38, 0x00, 0xFA);      // an old GPIO answer and a stray 0xFA

        new MpsseTransport(port, Timeout).Synchronize();

        Assert.Equal(new byte[] { 0xAB }, port.Writes[^1]);
    }

    [Fact]
    public void SynchronizeFailsWhenTheEngineDoesNotAnswer()
    {
        var port = new FakeFtdiPort(Chain());
        port.Open(default);                         // opened but never put into MPSSE mode

        var e = Assert.Throws<JtagAdapterException>(() => new MpsseTransport(port, Timeout).Synchronize());

        Assert.Equal(JtagAdapterError.OpenFailed, e.Error);
    }

    private static TapChainModel Chain() => new(ChainDescription.SingleNode(5, 0x1234_5679));

    private static FakeFtdiPort OpenPort()
    {
        var port = new FakeFtdiPort(Chain());
        port.Open(default);
        port.Configure(new FtdiPortOptions());
        return port;
    }
}
