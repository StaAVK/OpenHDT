using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;

namespace OpenHdt.Hdt.Tests.Frames;

/// <summary>Vectors computed by the 80-bit layout with atomic = 0 [S].</summary>
public class Frame80CodecTests
{
    private readonly Frame80Codec _codec = new();

    [Theory]
    [InlineData((byte)0x0, 0x0000000000000000UL, 0, "80: 02 00 00 00 00 00 00 00 00 00")]    // command 0, not NOP
    [InlineData((byte)0x1, 0x00000000FFFFFFF0UL, 0, "80: 06 00 F0 FF FF FF 00 00 00 00")]    // LOAD_ADDRESS 0xFFFFFFF0
    [InlineData((byte)0x2, 0x0000000000000009UL, 3, "80: 0A 0C 09 00 00 00 00 00 00 00")]    // READ_GPR rIP, core 3
    [InlineData((byte)0x6, 0x00000000C0000082UL, 1, "80: 1A 04 82 00 00 C0 00 00 00 00")]    // READ_MSR 0xC0000082, core 1
    [InlineData((byte)0xF, 0x0000000000000005UL, -1, "80: 3E 80 05 00 00 00 00 00 00 00")]   // SINGLE_STEP, all cores
    [InlineData((byte)0x7F, ulong.MaxValue, 31, "80: FE 7D FF FF FF FF FF FF FF FF")]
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
        var frame = _codec.Pack(0x06, value, CoreSelection.All);

        var response = _codec.Unpack(frame);

        // a command frame read back as a response is not ready: valid is bit 1, ready is bit 0
        Assert.False(response.Ready);
        Assert.Equal(value, response.Data);
        Assert.Equal(0x801Au, response.Status);
    }

    [Fact]
    public void Describes_TheFormat()
    {
        Assert.Equal(80, _codec.Bits);
        Assert.Equal(32, _codec.MaxCores);
        Assert.True(_codec.CanEncode(0x7F));
        Assert.False(_codec.CanEncode(0x80));
        Assert.True(_codec.CanAddress(CoreSelection.All));
        Assert.True(_codec.CanAddress(CoreSelection.Single(31)));
        Assert.False(_codec.CanAddress(new CoreSelection(0b0110)));
    }

    [Fact]
    public void Pack_Refuses_WhatDoesNotFit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _codec.Pack(0x80, 0, CoreSelection.All));
        Assert.Throws<ArgumentException>(() => _codec.Pack(0x2, 0, new CoreSelection(0b0110)));
    }

    [Fact]
    public void Unpack_Refuses_AnotherLength()
    {
        Assert.ThrowsAny<ArgumentException>(() => _codec.Unpack(BitString.AllZeros(79)));
        Assert.ThrowsAny<ArgumentException>(() => _codec.Unpack(BitString.AllZeros(81)));
    }

    private static CoreSelection Cores(int core) => core < 0 ? CoreSelection.All : CoreSelection.Single(core);
}
