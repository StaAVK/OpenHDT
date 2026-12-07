using OpenHdt.Hdt.Frames;

namespace OpenHdt.Hdt.Tests.Frames;

public class CoreSelectionTests
{
    [Fact]
    public void Single_IsOneBit()
    {
        var cores = CoreSelection.Single(5);

        Assert.True(cores.IsSingle);
        Assert.False(cores.IsAll);
        Assert.Equal(5, cores.Core);
        Assert.Equal(0x20u, cores.Mask);
    }

    [Fact]
    public void LastCore_IsNotAll()
    {
        Assert.NotEqual(CoreSelection.All, CoreSelection.Single(31));
        Assert.True(CoreSelection.Single(31).IsSingle);
    }

    [Fact]
    public void All_HasNoSingleCore()
    {
        Assert.True(CoreSelection.All.IsAll);
        Assert.False(CoreSelection.All.IsSingle);
        Assert.Throws<InvalidOperationException>(() => CoreSelection.All.Core);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(32)]
    public void Single_RefusesOutOfRange(int core)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CoreSelection.Single(core));
    }
}
