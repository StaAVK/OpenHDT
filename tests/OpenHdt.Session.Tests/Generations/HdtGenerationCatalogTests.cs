using OpenHdt.Session.Generations;

namespace OpenHdt.Session.Tests.Generations;

/// <summary>The catalog finds the generation by family and refuses one it does not know.</summary>
public sealed class HdtGenerationCatalogTests
{
    [Fact]
    public void K7_ByFamily()
    {
        var k7 = HdtGenerationCatalog.Find(7);

        Assert.NotNull(k7);
        Assert.Equal("K7", k7.Name);
        Assert.Equal(7, k7.Family);
    }

    [Fact]
    public void UnknownFamily_None()
    {
        Assert.Null(HdtGenerationCatalog.Find(10));
    }
}
