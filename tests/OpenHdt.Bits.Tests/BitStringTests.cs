namespace OpenHdt.Bits.Tests;

public class BitStringTests
{
    [Fact]
    public void Default_IsEmpty()
    {
        BitString value = default;

        Assert.Equal(0, value.Length);
        Assert.True(value.AsBytes().IsEmpty);
        Assert.Equal(BitString.Empty, value);
        Assert.Equal("0:", value.ToString());
    }

    [Theory]
    [InlineData(0, "0:")]
    [InlineData(1, "1: 01")]
    [InlineData(10, "10: FF 03")]
    [InlineData(16, "16: FF FF")]
    public void AllOnes_KeepsTheTailZero(int length, string expected)
    {
        Assert.Equal(expected, BitString.AllOnes(length).ToString());
    }

    [Fact]
    public void AllZeros_AreZeros()
    {
        Assert.Equal("12: 00 00", BitString.AllZeros(12).ToString());
    }

    [Theory]
    [InlineData(6)]
    [InlineData(32)]
    [InlineData(80)]
    [InlineData(128)]
    public void FromUInt128_ThenToUInt128_ReturnsTheValue(int length)
    {
        UInt128 value = UInt128.MaxValue >> (128 - length);

        Assert.Equal(value, BitString.FromUInt128(value, length).ToUInt128());
    }

    [Fact]
    public void FromUInt128_PutsBitZeroFirst()
    {
        Assert.Equal("38: 0A 00 00 00 00", BitString.FromUInt128(0x0A, 38).ToString());
    }

    [Fact]
    public void FromUInt128_Refuses_BitsAboveTheLength()
    {
        Assert.ThrowsAny<ArgumentException>(() => BitString.FromUInt128(0x40, 6));
        Assert.ThrowsAny<ArgumentException>(() => BitString.FromUInt128(0, 129));
        Assert.ThrowsAny<ArgumentException>(() => BitString.FromUInt128(0, -1));
    }

    [Fact]
    public void ToUInt_RefusesLongerStrings()
    {
        Assert.Equal(0x1122334455667788UL, BitString.FromUInt128(0x1122334455667788, 64).ToUInt64());
        Assert.Equal(0x006A0003u, BitString.FromUInt128(0x006A0003, 32).ToUInt32());
        Assert.Throws<InvalidOperationException>(() => BitString.AllZeros(33).ToUInt32());
        Assert.Throws<InvalidOperationException>(() => BitString.AllZeros(65).ToUInt64());
        Assert.Throws<InvalidOperationException>(() => BitString.AllZeros(129).ToUInt128());
    }

    [Fact]
    public void FromBytes_DropsBitsAboveTheLength_AndCopies()
    {
        byte[] source = [0xFF, 0xFF];
        var value = BitString.FromBytes(source, 10);
        source[0] = 0;

        Assert.Equal("10: FF 03", value.ToString());
        Assert.ThrowsAny<ArgumentException>(() => BitString.FromBytes([0xFF], 10));
    }

    [Fact]
    public void Indexer_ReadsBitsInShiftOrder()
    {
        var value = BitString.FromUInt128(0b101, 3);

        Assert.True(value[0]);
        Assert.False(value[1]);
        Assert.True(value[2]);
        Assert.Throws<ArgumentOutOfRangeException>(() => value[3]);
        Assert.Throws<ArgumentOutOfRangeException>(() => value[-1]);
    }

    [Fact]
    public void Slice_TakesBitsFromAnyOffset()
    {
        var value = BitString.FromUInt128(0x1234, 16);

        Assert.Equal(BitString.FromUInt128(0x23, 8), value.Slice(4, 8));
        Assert.Equal(BitString.FromUInt128(0x34, 8), value.Slice(0, 8));
        Assert.Equal(BitString.Empty, value.Slice(16, 0));
        Assert.ThrowsAny<ArgumentException>(() => value.Slice(10, 7));
        Assert.ThrowsAny<ArgumentException>(() => value.Slice(-1, 2));
    }

    [Fact]
    public void Concat_PutsTheFirstPartInTheLowBits()
    {
        var joined = BitString.Concat(BitString.FromUInt128(0x4, 4), BitString.FromUInt128(0x23, 8), BitString.FromUInt128(0x1, 4));

        Assert.Equal(BitString.FromUInt128(0x1234, 16), joined);
        Assert.Equal(BitString.Empty, BitString.Concat());
    }

    [Fact]
    public void SliceThenConcat_ReturnsTheString()
    {
        var value = BitString.Parse("75: 0A 40 DE 99 55 11 CD 88 44 07");

        Assert.Equal(value, BitString.Concat(value.Slice(0, 13), value.Slice(13, 1), value.Slice(14, 61)));
    }

    [Fact]
    public void Equality_ComparesLengthAndBits()
    {
        Assert.NotEqual(BitString.AllZeros(8), BitString.AllZeros(9));
        Assert.True(BitString.AllOnes(9) == BitString.FromUInt128(0x1FF, 9));
        Assert.True(BitString.AllOnes(9) != BitString.AllZeros(9));
        Assert.Equal(BitString.AllOnes(9).GetHashCode(), BitString.FromUInt128(0x1FF, 9).GetHashCode());
    }

    [Theory]
    [InlineData("0:")]
    [InlineData("1: 01")]
    [InlineData("74: 0A 40 00 00 00 00 00 00 00 00")]
    public void Parse_ReadsWhatToStringWrites(string text)
    {
        Assert.Equal(text, BitString.Parse(text).ToString());
    }

    [Theory]
    [InlineData("10: FF")]       // too few bytes
    [InlineData("10: FF 07")]    // a bit above the length
    [InlineData("FF 03")]        // no length
    public void Parse_Refuses_MalformedText(string text)
    {
        Assert.Throws<FormatException>(() => BitString.Parse(text));
    }

    [Theory]
    [InlineData(0, true, "12: 01 08")]
    [InlineData(9, true, "12: 00 0A")]
    [InlineData(11, false, "12: 00 00")]
    [InlineData(11, true, "12: 00 08")]
    public void WithBit_ChangesOnlyThatBit(int index, bool value, string expected)
    {
        var original = BitString.Parse("12: 00 08");

        var changed = original.WithBit(index, value);

        Assert.Equal(expected, changed.ToString());
        Assert.Equal("12: 00 08", original.ToString());
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(12)]
    public void WithBit_Refuses_AnIndexOutsideTheString(int index)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => BitString.AllZeros(12).WithBit(index, true));
    }
}
