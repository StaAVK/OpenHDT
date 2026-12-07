using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;

namespace OpenHdt.Hdt.Tests.Frames;

/// <summary>
/// The 74-bit vectors, computed by the old HDT version: the codec follows it, with bit 8 always 0 [S].
/// </summary>
public class Frame74CodecTests
{
    private readonly Frame74Codec _codec = new();

    [Theory]
    [InlineData((byte)0x02, 0x0000000000000010UL, "74: 0A 40 00 00 00 00 00 00 00 00")]
    [InlineData((byte)0x0F, 0x1122334455667788UL, "74: 3E 20 DE 99 55 11 CD 88 44 00")]
    [InlineData((byte)0x11, 0x1122334455667788UL, "74: 46 20 DE 99 55 11 CD 88 44 00")]   // cmd[5:4] in bits 7:6
    [InlineData((byte)0x3F, ulong.MaxValue, "74: FE FC FF FF FF FF FF FF FF 03")]         // bit 8 stays 0
    public void Pack_MatchesVectors(byte command, ulong value, string expected)
    {
        Assert.Equal(BitString.Parse(expected), _codec.Pack(command, value, Cores(0)));
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(0x1122334455667788UL)]
    [InlineData(ulong.MaxValue)]
    public void PackThenUnpack_ReturnsTheValue(ulong value)
    {
        var frame = _codec.Pack(0x0F, value, CoreSelection.Single(0));

        var response = _codec.Unpack(frame);

        // a command frame read back as a response is not ready: valid is bit 1, ready is bit 0
        Assert.False(response.Ready);
        Assert.Equal(value, response.Data);
        Assert.Equal(0x03Eu, response.Status);
    }

    [Fact]
    public void Unpack_ZeroBitZero_IsNotReady()
    {
        var response = _codec.Unpack(BitString.Parse("74: 02 00 00 00 00 00 00 00 00 00"));

        Assert.False(response.Ready);
        Assert.Equal(0x002u, response.Status);
    }

    [Fact]
    public void Describes_TheFormat()
    {
        Assert.Equal(74, _codec.Bits);
        Assert.Equal(1, _codec.MaxCores);
        Assert.True(_codec.CanEncode(0x0F));
        Assert.True(_codec.CanEncode(0x11));
        Assert.True(_codec.CanEncode(0x3F));
        Assert.False(_codec.CanEncode(0x40));
        Assert.False(_codec.CanEncode(0x80));
        Assert.True(_codec.CanAddress(CoreSelection.All));
        Assert.False(_codec.CanAddress(CoreSelection.Single(1)));
    }

    [Fact]
    public void Pack_Refuses_WhatDoesNotFit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _codec.Pack(0x40, 0, CoreSelection.All));
        Assert.Throws<ArgumentException>(() => _codec.Pack(0x2, 0, CoreSelection.Single(1)));
    }

    [Fact]
    public void Unpack_Refuses_AnotherLength()
    {
        Assert.ThrowsAny<ArgumentException>(() => _codec.Unpack(BitString.AllZeros(73)));
        Assert.ThrowsAny<ArgumentException>(() => _codec.Unpack(BitString.AllZeros(75)));
    }

    private static CoreSelection Cores(int core) => core < 0 ? CoreSelection.All : CoreSelection.Single(core);
}
