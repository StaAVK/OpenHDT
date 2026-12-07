using ModelContextProtocol;
using OpenHdt.Bits;
using OpenHdt.Mcp.Values;

namespace OpenHdt.Mcp.Tests.Values;

/// <summary>Hex strings in and out.</summary>
public sealed class HexTests
{
    [Theory]
    [InlineData("DC000", 0xDC000UL)]
    [InlineData("0xdc000", 0xDC000UL)]
    [InlineData(" FFFF_FFF0 ", 0xFFFF_FFF0UL)]
    [InlineData("1000", 0x1000UL)]
    [InlineData("FFFFFFFFFFFFFFFF", ulong.MaxValue)]
    public void NumbersAreHex(string text, ulong expected)
    {
        Assert.Equal(expected, Hex.Parse(text, "address"));
    }

    [Theory]
    [InlineData("")]
    [InlineData("0x")]
    [InlineData("12G")]
    [InlineData("-1")]
    [InlineData("1_0000_0000_0000_0000")]
    public void NotAHexNumberIsAToolError_NamingTheParameter(string text)
    {
        var error = Assert.Throws<McpException>(() => Hex.Parse(text, "address"));

        Assert.StartsWith("address:", error.Message);
    }

    [Fact]
    public void ThirtyTwoBitsAndPortsAreChecked()
    {
        Assert.Throws<McpException>(() => Hex.ParseUInt32("1_0000_0000", "address"));
        Assert.Throws<McpException>(() => Hex.ParsePort("10000"));
        Assert.Equal((ushort)0xCF8, Hex.ParsePort("cf8"));
    }

    [Fact]
    public void ABitStringHasFourBitsADigit_TheFirstDigitHigh()
    {
        var value = Hex.ParseBits("1_2345");

        Assert.Equal(20, value.Length);
        Assert.Equal(0x12345UL, value.ToUInt64());
    }

    [Fact]
    public void ABitStringPrintsAsManyDigitsAsItHasBits()
    {
        Assert.Equal("0001", Hex.Format(BitString.FromUInt128(1, 16)));
        Assert.Equal("3FFFFFFFFF", Hex.Format(BitString.AllOnes(38)));
        Assert.Equal("00000000000000000000000000000001", Hex.Format(BitString.FromUInt128(1, 128)));
    }

    [Fact]
    public void BytesAreInMemoryOrder_SpacesAllowed()
    {
        Assert.Equal(new byte[] { 0x90, 0xCC, 0x01 }, Hex.ParseBytes("90cc 01"));
        Assert.Throws<McpException>(() => Hex.ParseBytes("90c"));
        Assert.Throws<McpException>(() => Hex.ParseBytes(""));
    }

    [Fact]
    public void ADumpHasSixteenBytesALine_WithAscii()
    {
        var dump = HexDump.Format(0xFFFF0, "Hello, world! 0123"u8);

        Assert.Equal(
            "000FFFF0  48 65 6C 6C 6F 2C 20 77 6F 72 6C 64 21 20 30 31  Hello, world! 01\n" +
            "00100000  32 33                                            23\n", dump);
    }
}
