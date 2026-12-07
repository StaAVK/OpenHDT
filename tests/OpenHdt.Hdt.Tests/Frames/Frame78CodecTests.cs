using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;

namespace OpenHdt.Hdt.Tests.Frames;

/// <summary>
/// The 78-bit vectors are computed by the old HDT version, with a free core field. By the new version
/// the core field is <c>1 &lt;&lt; core</c> or 0xF; the vectors here are the old ones with this field replaced [S].
/// </summary>
public class Frame78CodecTests
{
    private readonly Frame78Codec _codec = new();

    [Theory]
    [InlineData((byte)0x02, 0x0000000000000010UL, 0, "78: 0A 04 04 00 00 00 00 00 00 00")]    // old, field 0: 0A 00 04 …
    [InlineData((byte)0x0F, 0x1122334455667788UL, 0, "78: 3E 04 E2 9D 59 15 D1 8C 48 04")]    // old, field 0: 3E 00 E2 …
    [InlineData((byte)0x02, 0x0000000000000010UL, 3, "78: 0A 20 04 00 00 00 00 00 00 00")]
    [InlineData((byte)0x05, 0x0000000000000005UL, -1, "78: 16 7C 01 00 00 00 00 00 00 00")]   // all cores: mask 0xF
    [InlineData((byte)0x7F, ulong.MaxValue, 1, "78: FE C9 FF FF FF FF FF FF FF 3F")]         // atomic, bit 9, stays 0
    public void Pack_MatchesVectors(byte command, ulong value, int core, string expected)
    {
        Assert.Equal(BitString.Parse(expected), _codec.Pack(command, value, Cores(core)));
    }

    [Theory]
    [InlineData(0UL)]
    [InlineData(0x1122334455667788UL)]
    [InlineData(ulong.MaxValue)]
    public void PackThenUnpack_ReturnsTheValue(ulong value)
    {
        var frame = _codec.Pack(0x06, value, CoreSelection.Single(2));

        var response = _codec.Unpack(frame);

        // a command frame read back as a response is not ready: valid is bit 1, ready is bit 0
        Assert.False(response.Ready);
        Assert.Equal(value, response.Data);
        Assert.Equal(0x101Au, response.Status);
    }

    [Fact]
    public void Describes_TheFormat()
    {
        Assert.Equal(78, _codec.Bits);
        Assert.Equal(4, _codec.MaxCores);
        Assert.True(_codec.CanEncode(0x7F));
        Assert.False(_codec.CanEncode(0x80));
        Assert.True(_codec.CanAddress(CoreSelection.All));
        Assert.True(_codec.CanAddress(CoreSelection.Single(3)));
        Assert.False(_codec.CanAddress(CoreSelection.Single(4)));
        Assert.False(_codec.CanAddress(new CoreSelection(0b0011)));
        Assert.False(_codec.CanAddress(default));
    }

    [Fact]
    public void Pack_Refuses_WhatDoesNotFit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _codec.Pack(0x80, 0, CoreSelection.All));
        Assert.Throws<ArgumentException>(() => _codec.Pack(0x2, 0, CoreSelection.Single(4)));
        Assert.Throws<ArgumentException>(() => _codec.Pack(0x2, 0, new CoreSelection(0b0011)));
    }

    [Fact]
    public void Unpack_Refuses_AnotherLength()
    {
        Assert.ThrowsAny<ArgumentException>(() => _codec.Unpack(BitString.AllZeros(77)));
        Assert.ThrowsAny<ArgumentException>(() => _codec.Unpack(BitString.AllZeros(79)));
    }

    private static CoreSelection Cores(int core) => core < 0 ? CoreSelection.All : CoreSelection.Single(core);
}
