using OpenHdt.Bits;
using OpenHdt.Jtag.Ftdi.Mpsse;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.SoftTap.Primitives;

namespace OpenHdt.Jtag.Ftdi.Tests.Mpsse;

/// <summary>Where the answer bits of each command land.</summary>
public sealed class MpsseBatchDecodeTests
{
    [Fact]
    public void TmsReadTakesTheFirstSampleFromBitEightMinusN()
    {
        var buffer = new BitStringBuilder(8);
        var batch = new MpsseBatch();
        batch.ClockTms(0b011, 3, new BitTarget(buffer, 5));

        batch.Decode([0b0010_0000]);        // after 3 clocks the first sample sits at bit 5

        Assert.Equal(0b0010_0000u, buffer.ToBitString().ToUInt32());
    }

    [Fact]
    public void BitsReadComeFromTheUpperPositions()
    {
        var buffer = new BitStringBuilder(8);
        var batch = new MpsseBatch();
        batch.ShiftBits(0, 3, new BitTarget(buffer, 0));

        batch.Decode([0b1010_0000]);        // bits 5, 6, 7 of the answer are samples 0, 1, 2

        Assert.Equal(0b101u, buffer.ToBitString().ToUInt32());
    }

    [Fact]
    public void BytesReadAreCopiedAtAByteBoundary()
    {
        var buffer = new BitStringBuilder(24);
        var batch = new MpsseBatch();
        batch.ShiftBytes([0, 0], new BitTarget(buffer, 8));

        batch.Decode([0x12, 0x34]);

        Assert.Equal(BitString.Parse("24: 00 12 34"), buffer.ToBitString());
    }

    [Fact]
    public void BytesReadAreShiftedToAnUnalignedOffset()
    {
        var buffer = new BitStringBuilder(24);
        var batch = new MpsseBatch();
        batch.ShiftBytes([0, 0], new BitTarget(buffer, 4));

        batch.Decode([0x12, 0x34]);

        Assert.Equal(BitString.Parse("24: 20 41 03"), buffer.ToBitString());
    }

    [Fact]
    public void ExistingBitsOutsideTheTargetAreKept()
    {
        var buffer = new BitStringBuilder(8);
        buffer.Write(0, [0xFF], 8);
        var batch = new MpsseBatch();
        batch.ShiftBits(0, 2, new BitTarget(buffer, 3));

        batch.Decode([0b0000_0000]);

        Assert.Equal(0b1110_0111u, buffer.ToBitString().ToUInt32());
    }

    [Theory]
    [InlineData(false, 0b0100_0000, true)]      // active high, pin high → asserted
    [InlineData(false, 0b0000_0000, false)]
    [InlineData(true, 0b0100_0000, false)]      // active low, pin high → released
    [InlineData(true, 0b0000_0000, true)]
    public void PinReadsGiveTheLogicalLevel(bool activeLow, byte answer, bool asserted)
    {
        var queue = new JtagQueue();
        var read = queue.ReadLine(new LineId("X", LineDirection.Input));
        var batch = new MpsseBatch();
        batch.ReadPin(new PinAssignment(FtdiPin.AdBus6, activeLow), read);

        batch.Decode([answer]);
        queue.MarkExecuted();

        Assert.Equal(asserted, read.Level);
    }

    [Fact]
    public void AnswersAreTakenInTheOrderTheReadsWereQueued()
    {
        var first = new BitStringBuilder(8);
        var second = new BitStringBuilder(16);
        var queue = new JtagQueue();
        var read = queue.ReadLine(new LineId("X", LineDirection.Input));
        var batch = new MpsseBatch();
        batch.ShiftBits(0, 8, new BitTarget(first, 0));
        batch.ShiftBytes([0, 0], null);                 // no answer
        batch.ReadPin(new PinAssignment(FtdiPin.AcBus2, false), read);
        batch.ShiftBytes([0, 0], new BitTarget(second, 0));

        batch.Decode([0xAA, 0b0000_0100, 0x55, 0x66]);
        queue.MarkExecuted();

        Assert.Equal(0xAAu, first.ToBitString().ToUInt32());
        Assert.True(read.Level);
        Assert.Equal(BitString.Parse("16: 55 66"), second.ToBitString());
    }

    [Fact]
    public void TooFewAnswerBytesAreRefused()
    {
        var batch = new MpsseBatch();
        batch.ShiftBytes([0, 0], new BitTarget(new BitStringBuilder(16), 0));

        Assert.Throws<ArgumentException>(() => batch.Decode([0x00]));
    }
}
