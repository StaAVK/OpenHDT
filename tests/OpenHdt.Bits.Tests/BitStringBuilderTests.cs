namespace OpenHdt.Bits.Tests;

public class BitStringBuilderTests
{
    [Fact]
    public void NewBuilder_IsAllZeros()
    {
        Assert.Equal(BitString.AllZeros(10), new BitStringBuilder(10).ToBitString());
    }

    [Fact]
    public void Indexer_SetsAndClearsBits()
    {
        var builder = new BitStringBuilder(10);
        builder[0] = true;
        builder[9] = true;
        builder[3] = true;
        builder[3] = false;

        Assert.Equal("10: 01 02", builder.ToBitString().ToString());
        Assert.True(builder[9]);
        Assert.Throws<ArgumentOutOfRangeException>(() => builder[10] = true);
    }

    [Fact]
    public void Write_PutsARunOfBitsAtAnyOffset()
    {
        var builder = new BitStringBuilder(16);
        builder.Write(4, [0xAB], 8);

        Assert.Equal(BitString.FromUInt128(0x0AB0, 16), builder.ToBitString());
    }

    [Fact]
    public void Write_Refuses_WhatDoesNotFit()
    {
        var builder = new BitStringBuilder(16);

        Assert.ThrowsAny<ArgumentException>(() => builder.Write(12, [0xFF], 8));
        Assert.ThrowsAny<ArgumentException>(() => builder.Write(0, [0xFF], 9));
    }

    [Fact]
    public void WriteValue_PutsAFieldAtAnyOffset()
    {
        var builder = new BitStringBuilder(16);
        builder.Write(3, 0x15ul, 5);

        Assert.Equal(BitString.FromUInt128(0x15 << 3, 16), builder.ToBitString());
    }

    [Fact]
    public void WriteValue_OverwritesTheWholeField_ZerosToo()
    {
        var builder = new BitStringBuilder(8);
        builder.Write(0, 0xFFul, 8);
        builder.Write(2, 0b0101ul, 4);

        Assert.Equal(BitString.FromUInt128(0b1101_0111, 8), builder.ToBitString());
    }

    [Fact]
    public void WriteValue_TakesAFull64BitValue()
    {
        var builder = new BitStringBuilder(74);
        builder.Write(10, ulong.MaxValue, 64);

        Assert.Equal(BitString.FromUInt128((UInt128)ulong.MaxValue << 10, 74), builder.ToBitString());
        Assert.Equal(ulong.MaxValue, builder.ToBitString().Slice(10, 64).ToUInt64());
    }

    [Fact]
    public void WriteValue_ZeroBits_ChangesNothing()
    {
        var builder = new BitStringBuilder(4);
        builder.Write(4, 0ul, 0);

        Assert.Equal(BitString.AllZeros(4), builder.ToBitString());
    }

    [Fact]
    public void WriteValue_Refuses_AValueWiderThanTheField()
    {
        var builder = new BitStringBuilder(16);

        var error = Assert.Throws<ArgumentException>(() => builder.Write(0, 0x10ul, 4));
        Assert.Equal("value", error.ParamName);
        Assert.Equal(BitString.AllZeros(16), builder.ToBitString());
    }

    [Fact]
    public void WriteValue_Refuses_AFieldOutsideTheString()
    {
        var builder = new BitStringBuilder(16);

        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Write(12, 0ul, 5));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Write(-1, 0ul, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => builder.Write(0, 0ul, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => new BitStringBuilder(80).Write(0, 0ul, 65));
    }

    [Fact]
    public void ToBitString_Copies()
    {
        var builder = new BitStringBuilder(4);
        var before = builder.ToBitString();
        builder[0] = true;

        Assert.Equal(BitString.AllZeros(4), before);
    }
}
