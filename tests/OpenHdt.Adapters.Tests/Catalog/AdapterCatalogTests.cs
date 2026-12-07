using Microsoft.Extensions.Configuration;
using OpenHdt.Adapters.Catalog;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Ftdi.Adapter;

namespace OpenHdt.Adapters.Tests.Catalog;

public class AdapterCatalogTests
{
    private static readonly Dictionary<string, string?> Ft232h = new()
    {
        ["Adapter:Kind"] = "Ft232h",
        ["Adapter:Lines:TRST#:Pin"] = "AdBus4",
        ["Adapter:Lines:TRST#:ActiveLow"] = "true",
    };

    [Fact]
    public void KnowsTheFt232h() =>
        Assert.Equal(["Ft232h"], AdapterCatalog.Kinds.Select(k => k.Name));

    [Fact]
    public void CreatesTheKindTheSettingsName() =>
        Assert.IsType<FtdiAdapter>(Create(Ft232h)());

    [Fact]
    public void IgnoresTheCaseOfTheKind() =>
        Assert.IsType<FtdiAdapter>(Create(new(Ft232h) { ["Adapter:Kind"] = "FT232H" })());

    [Fact]
    public void IgnoresKeysOutsideTheAdapter()
    {
        // OPENHDT_DB and the like reach the top level through the prefix of the variables
        Assert.IsType<FtdiAdapter>(Create(new(Ft232h) { ["DB"] = @"C:\registers.db", ["HW"] = "1" })());
    }

    [Fact]
    public void FailsWithoutAKind()
    {
        var values = new Dictionary<string, string?>(Ft232h);
        values.Remove("Adapter:Kind");

        var error = Assert.Throws<InvalidDataException>(() => Create(values));
        Assert.Contains("Adapter:Kind is missing", error.Message);
        Assert.Contains("Ft232h", error.Message);
    }

    [Fact]
    public void FailsWithoutTheSection()
    {
        var error = Assert.Throws<InvalidDataException>(() => Create(new() { ["TckHz"] = "10000000" }));
        Assert.Contains("Adapter:Kind is missing", error.Message);
    }

    [Fact]
    public void FailsOnAnUnknownKind()
    {
        var error = Assert.Throws<InvalidDataException>(() => Create(new(Ft232h) { ["Adapter:Kind"] = "JLink" }));
        Assert.Contains("'JLink' is not a known adapter (Ft232h)", error.Message);
    }

    private static Func<IJtagAdapter> Create(Dictionary<string, string?> values) =>
        AdapterCatalog.Create(new ConfigurationBuilder().AddInMemoryCollection(values).Build());
}
