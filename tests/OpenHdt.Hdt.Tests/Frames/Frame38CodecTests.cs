using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;

namespace OpenHdt.Hdt.Tests.Frames;

/// <summary>Vectors seen on the K7 board [H].</summary>
public class Frame38CodecTests
{
    private readonly Frame38Codec _codec = new();

    [Theory]
    [InlineData((byte)0x1, 0xFFFFFFF0UL, "38: 06 FC FF FF 3F")]   // LOAD_ADDRESS 0xFFFFFFF0
    [InlineData((byte)0x2, 0x00000000UL, "38: 0A 00 00 00 00")]   // READ_GPR rAX
    [InlineData((byte)0x2, 0x00000009UL, "38: 4A 02 00 00 00")]   // READ_GPR rIP
    [InlineData((byte)0x4, 0x00000000UL, "38: 12 00 00 00 00")]   // READ_SRB CR0
    [InlineData((byte)0x6, 0x00000010UL, "38: 1A 04 00 00 00")]   // READ_MSR 0x10
    [InlineData((byte)0x6, 0xC0000082UL, "38: 9A 20 00 00 30")]   // READ_MSR 0xC0000082
    [InlineData((byte)0xE, 0x00000000UL, "38: 3A 00 00 00 00")]   // READ memory 8
    [InlineData((byte)0xE, 0x00000001UL, "38: 7A 00 00 00 00")]   // READ memory 16
    [InlineData((byte)0xE, 0x00000002UL, "38: BA 00 00 00 00")]   // READ memory 32
    [InlineData((byte)0xF, 0x00000005UL, "38: 7E 01 00 00 00")]   // MISC SINGLE_STEP
    [InlineData((byte)0xF, 0x00000006UL, "38: BE 01 00 00 00")]   // MISC RESUME
    public void Pack_MatchesBoardVectors(byte command, ulong value, string expected)
    {
        Assert.Equal(BitString.Parse(expected), _codec.Pack(command, value, Cores(0)));
        Assert.Equal(BitString.Parse(expected), _codec.Pack(command, value, Cores(-1)));
    }

    // NOP on the board is the all-zero frame, a rule of the pipeline, not of the codec [H]; command 0 is a different
    // frame that carries the marker, it is seen in the trace of a memory read
    [Fact]
    public void Pack_CommandZero_CarriesTheMarker()
    {
        Assert.Equal(BitString.Parse("38: 02 00 00 00 00"), _codec.Pack(0x0, 0, Cores(0)));
    }

    [Fact]
    public void Unpack_ReadyResponse()
    {
        var response = _codec.Unpack(BitString.Parse("38: 81 07 00 00 18"));

        Assert.True(response.Ready);
        Assert.Equal(0x6000001EUL, response.Data);
        Assert.Equal(0x01u, response.Status);
    }

    [Fact]
    public void Unpack_BusyAfterWbinvd_IsNotReady()
    {
        var response = _codec.Unpack(BitString.Parse("38: 62 00 00 00 00"));

        Assert.False(response.Ready);
        Assert.Equal(0x22u, response.Status);
    }

    [Fact]
    public void Describes_TheFormat()
    {
        Assert.Equal("38", _codec.Name);
        Assert.Equal(38, _codec.Bits);
        Assert.Equal(1, _codec.MaxCores);
        Assert.True(_codec.CanEncode(0xF));
        Assert.False(_codec.CanEncode(0x10));
        Assert.True(_codec.CanAddress(CoreSelection.All));
        Assert.True(_codec.CanAddress(CoreSelection.Single(0)));
        Assert.False(_codec.CanAddress(CoreSelection.Single(1)));
    }

    [Fact]
    public void Pack_Refuses_WhatDoesNotFit()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => _codec.Pack(0x10, 0, CoreSelection.All));
        Assert.Throws<ArgumentException>(() => _codec.Pack(0x2, 0, CoreSelection.Single(1)));
        Assert.Throws<ArgumentOutOfRangeException>(() => _codec.Pack(0x1, 0x1_0000_0000, CoreSelection.All));
    }

    [Fact]
    public void Unpack_Refuses_AnotherLength()
    {
        Assert.ThrowsAny<ArgumentException>(() => _codec.Unpack(BitString.AllZeros(37)));
        Assert.ThrowsAny<ArgumentException>(() => _codec.Unpack(BitString.AllZeros(39)));
    }

    private static CoreSelection Cores(int core) => core < 0 ? CoreSelection.All : CoreSelection.Single(core);
}
