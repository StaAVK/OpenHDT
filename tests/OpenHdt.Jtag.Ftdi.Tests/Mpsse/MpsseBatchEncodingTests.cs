using OpenHdt.Bits;
using OpenHdt.Jtag.Ftdi.Mpsse;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.SoftTap.Primitives;

namespace OpenHdt.Jtag.Ftdi.Tests.Mpsse;

/// <summary>Command bytes compared byte for byte with FTDI AN_108.</summary>
public sealed class MpsseBatchEncodingTests
{
    private static readonly BitTarget Somewhere = new(new BitStringBuilder(64), 0);

    [Fact]
    public void TmsWithoutRead()
    {
        var batch = new MpsseBatch();

        batch.ClockTms(0x83, 3, tdo: null);     // TMS 1 1 0, TDI held high

        Assert.Equal(new byte[] { 0x4B, 0x02, 0x83 }, batch.Commands.ToArray());
        Assert.Equal(0, batch.AnswerBytes);
    }

    [Fact]
    public void TmsWithRead()
    {
        var batch = new MpsseBatch();

        batch.ClockTms(0x01, 1, Somewhere);

        Assert.Equal(new byte[] { 0x6B, 0x00, 0x01 }, batch.Commands.ToArray());
        Assert.Equal(1, batch.AnswerBytes);
    }

    [Fact]
    public void BytesWithoutRead()
    {
        var batch = new MpsseBatch();

        batch.ShiftBytes([0x12, 0x34], tdo: null);

        Assert.Equal(new byte[] { 0x19, 0x01, 0x00, 0x12, 0x34 }, batch.Commands.ToArray());
        Assert.Equal(0, batch.AnswerBytes);
    }

    [Fact]
    public void BytesWithReadAndASixteenBitLength()
    {
        var batch = new MpsseBatch();

        batch.ShiftBytes(new byte[300], Somewhere with { Buffer = new BitStringBuilder(2400) });

        Assert.Equal(new byte[] { 0x39, 0x2B, 0x01 }, batch.Commands[..3].ToArray());    // length 299 = 0x012B
        Assert.Equal(303, batch.CommandBytes);
        Assert.Equal(300, batch.AnswerBytes);
    }

    [Fact]
    public void BitsWithAndWithoutRead()
    {
        var batch = new MpsseBatch();

        batch.ShiftBits(0x05, 3, tdo: null);
        batch.ShiftBits(0xFF, 8, Somewhere);

        Assert.Equal(new byte[] { 0x1B, 0x02, 0x05, 0x3B, 0x07, 0xFF }, batch.Commands.ToArray());
        Assert.Equal(1, batch.AnswerBytes);
    }

    [Theory]
    [InlineData(3, new byte[] { 0x8E, 0x02 })]
    [InlineData(8, new byte[] { 0x8F, 0x00, 0x00 })]
    [InlineData(20, new byte[] { 0x8F, 0x01, 0x00, 0x8E, 0x03 })]
    [InlineData(1000, new byte[] { 0x8F, 0x7C, 0x00 })]        // 125 bytes of clocks: 3 bytes instead of 429 in TMS blocks
    public void IdleUsesClockOnlyCommands(int clocks, byte[] expected)
    {
        var batch = new MpsseBatch();

        batch.Idle(clocks);

        Assert.Equal(expected, batch.Commands.ToArray());
    }

    [Fact]
    public void IdleLongerThanOneCommandIsSplit()
    {
        var batch = new MpsseBatch();

        batch.Idle(MpsseBatch.MaxIdleBytes * 8 + 8);

        Assert.Equal(new byte[] { 0x8F, 0xFF, 0xFF, 0x8F, 0x00, 0x00 }, batch.Commands.ToArray());
    }

    [Fact]
    public void GpioWritesBothBytes()
    {
        var gpio = new GpioState { Tms = true };
        gpio.SetLevel(FtdiPin.AdBus5, true);
        gpio.SetDirection(FtdiPin.AdBus5, true);
        gpio.SetDirection(FtdiPin.AcBus1, true);
        var batch = new MpsseBatch();

        batch.SetGpio(gpio);

        Assert.Equal(new byte[] { 0x80, 0x28, 0x2B, 0x82, 0x00, 0x02 }, batch.Commands.ToArray());
    }

    [Fact]
    public void PinReadsPickTheirByte()
    {
        var queue = new JtagQueue();
        var line = new LineId("X", LineDirection.Input);
        var batch = new MpsseBatch();

        batch.ReadPin(new PinAssignment(FtdiPin.AdBus6, false), queue.ReadLine(line));
        batch.ReadPin(new PinAssignment(FtdiPin.AcBus0, false), queue.ReadLine(line));

        Assert.Equal(new byte[] { 0x81, 0x83 }, batch.Commands.ToArray());
        Assert.Equal(2, batch.AnswerBytes);
    }

    [Fact]
    public void DivisorIsLowByteFirst()
    {
        var batch = new MpsseBatch();

        batch.SetDivisor(0x1234);

        Assert.Equal(new byte[] { 0x86, 0x34, 0x12 }, batch.Commands.ToArray());
    }

    [Fact]
    public void EngineSetup()
    {
        var batch = new MpsseBatch();

        batch.ConfigureEngine();

        Assert.Equal(new byte[] { 0x8A, 0x97, 0x8D, 0x85 }, batch.Commands.ToArray());
    }

    [Fact]
    public void ArgumentsOutsideTheCommandLimitsAreRefused()
    {
        var batch = new MpsseBatch();

        Assert.Throws<ArgumentOutOfRangeException>(() => batch.ClockTms(0, 0, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => batch.ClockTms(0, 8, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => batch.ShiftBits(0, 0, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => batch.ShiftBits(0, 9, null));
        Assert.Throws<ArgumentOutOfRangeException>(() => batch.ShiftBytes([], null));
        Assert.Throws<ArgumentOutOfRangeException>(() => batch.ShiftBytes(new byte[MpsseBatch.MaxShiftBytes + 1], null));
        Assert.Throws<ArgumentOutOfRangeException>(() => batch.Idle(0));
        Assert.True(batch.IsEmpty);
    }

    [Fact]
    public void ClearEmptiesTheBatch()
    {
        var batch = new MpsseBatch();
        batch.ShiftBits(0, 1, Somewhere);

        batch.Clear();

        Assert.True(batch.IsEmpty);
        Assert.Equal(0, batch.AnswerBytes);
    }
}
