using OpenHdt.Session.Generations;
using OpenHdt.Session.Generations.K8;

namespace OpenHdt.Session.Tests.Generations;

/// <summary>The size of L2 by SYS_INITL as HDT 9 decodes it for K8.</summary>
public sealed class K8L2CacheSizeReaderTests
{
    [Theory]
    // DH_E6 on the board: 512 KiB (2026-11-22)
    [InlineData(0xC409_C0D0UL, 512)]
    [InlineData(0x4000_1000UL, 1024)]
    [InlineData(0x4000_0000UL, 512)]
    [InlineData(0x2000_0000UL, 256)]
    [InlineData(0x2000_0008UL, 512)]
    [InlineData(0x1000_000CUL, 320)]
    [InlineData(0x0000_0000UL, 1024)]
    // the checks go in the order of HDT 9: bit 28 before bit 29
    [InlineData(0x3000_0004UL, 192)]
    public void Decode_AsHdt9(ulong sysInitL, int kib)
    {
        Assert.Equal(kib, K8L2CacheSizeReader.Decode(sysInitL));
    }

    [Fact]
    public void K8SizesItsL2Arrays_K7HasNoRule()
    {
        var k8 = ((IHdtGeneration)HdtGenerationCatalog.Find(8)!).L2CacheSizeReader;

        Assert.NotNull(k8);
        Assert.Equal(["L2 Tag Array", "L2 Data Array"], k8.Arrays);
        Assert.Null(((IHdtGeneration)HdtGenerationCatalog.Find(7)!).L2CacheSizeReader);
    }
}
