using OpenHdt.Hdt.Frames;

namespace OpenHdt.Hdt.Tests.Frames;

public sealed class HdtFrameCodecsTests
{
    [Theory]
    [InlineData(38)]
    [InlineData(74)]
    [InlineData(78)]
    [InlineData(80)]
    public void EveryWidthHasItsCodec(int bits)
    {
        Assert.Equal(bits, HdtFrameCodecs.ForBits(bits).Bits);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(64)]
    [InlineData(81)]
    public void AnUnknownWidthIsRefused(int bits)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => HdtFrameCodecs.ForBits(bits));
    }
}
