using Microsoft.Extensions.Configuration;
using OpenHdt.Adapters.Ft232h;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Jtag.Ftdi.Adapter;
using OpenHdt.Jtag.Ftdi.Config;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Adapters.Tests.Ft232h;

public class Ft232hAdapterKindTests
{
    private static readonly Dictionary<string, string?> Wiring = new()
    {
        ["Adapter:Kind"] = "Ft232h",
        ["Adapter:Lines:TRST#:Pin"] = "AdBus4",
        ["Adapter:Lines:TRST#:ActiveLow"] = "true",
        ["Adapter:Lines:DBREQ#:Pin"] = "AdBus5",
        ["Adapter:Lines:DBREQ#:ActiveLow"] = "true",
        ["Adapter:OutputEnable:Pin"] = "AcBus1",
        ["Adapter:OutputEnable:ActiveLow"] = "false",
    };

    [Fact]
    public void ReadsLinesAndOutputEnable()
    {
        var options = Read(Wiring);

        Assert.Equal(new PinAssignment(FtdiPin.AdBus4, true), options.Lines[StandardLines.Trst]);
        Assert.Equal(new PinAssignment(FtdiPin.AdBus5, true), options.Lines[HdtLines.DebugRequest]);
        Assert.Equal(2, options.Lines.Count);
        Assert.Equal(new PinAssignment(FtdiPin.AcBus1, false), options.OutputEnable);
    }

    [Fact]
    public void LeavesTheDefaultsWhenOptionalKeysAreMissing()
    {
        var options = Read(new() { ["Adapter:Lines:SRST#:Pin"] = "AcBus0", ["Adapter:Lines:SRST#:ActiveLow"] = "false" });
        var defaults = new FtdiAdapterOptions();

        Assert.Null(options.OutputEnable);
        Assert.Equal(defaults.TckHz, options.TckHz);
        Assert.Equal(defaults.Device, options.Device);
    }

    [Fact]
    public void ReadsTheDeviceAndTck()
    {
        var options = Read(new(Wiring)
        {
            ["Adapter:Device:Serial"] = "FT1234",
            ["Adapter:Device:Description"] = "",
            ["Adapter:Device:Index"] = "2",
            ["Adapter:TckHz"] = "5000000",
        });

        Assert.Equal("FT1234", options.Device.Serial);
        Assert.Null(options.Device.Description);
        Assert.Equal(2, options.Device.Index);
        Assert.Equal(5_000_000, options.TckHz);
    }

    [Fact]
    public void IgnoresTheCaseOfLineAndPinNames()
    {
        var options = Read(new() { ["Adapter:Lines:dbrdy:Pin"] = "adbus6", ["Adapter:Lines:dbrdy:ActiveLow"] = "False" });

        Assert.Equal(new PinAssignment(FtdiPin.AdBus6, false), options.Lines[HdtLines.DebugReady]);
    }

    [Fact]
    public void CreatesANewClosedAdapterOnEveryCall()
    {
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(Wiring).Build();
        var create = new Ft232hAdapterKind().Create(configuration.GetSection("Adapter"));

        var first = Assert.IsType<FtdiAdapter>(create());
        var second = Assert.IsType<FtdiAdapter>(create());

        Assert.NotSame(first, second);
    }

    [Fact]
    public void FailsWithoutLines() =>
        AssertFails(new() { ["Adapter:TckHz"] = "10000000" }, "Adapter:Lines");

    [Fact]
    public void FailsOnAnUnknownLine() =>
        AssertFails(new(Wiring) { ["Adapter:Lines:DBREQ:Pin"] = "AdBus7", ["Adapter:Lines:DBREQ:ActiveLow"] = "true" },
            "Adapter:Lines:DBREQ");

    [Fact]
    public void FailsOnAnUnknownPin() =>
        AssertFails(new(Wiring) { ["Adapter:Lines:TRST#:Pin"] = "AdBus8" }, "Adapter:Lines:TRST#:Pin");

    [Fact]
    public void FailsOnANumberForAPin() =>
        AssertFails(new(Wiring) { ["Adapter:Lines:TRST#:Pin"] = "4" }, "Adapter:Lines:TRST#:Pin");

    [Fact]
    public void FailsWithoutActiveLow() =>
        AssertFails(new() { ["Adapter:Lines:TRST#:Pin"] = "AdBus4" }, "Adapter:Lines:TRST#:ActiveLow");

    [Fact]
    public void FailsOnAPinOfTwoLines()
    {
        // the configuration gives the lines in the order of their names: TRST# finds AdBus4 taken by DBREQ#
        var values = new Dictionary<string, string?>(Wiring) { ["Adapter:Lines:DBREQ#:Pin"] = "AdBus4" };

        var error = Assert.Throws<InvalidDataException>(() => Read(values));
        Assert.Contains("Adapter:Lines:TRST# uses AdBus4, the pin of DBREQ#", error.Message);
    }

    [Fact]
    public void FailsOnALineOnThePinOfOutputEnable() =>
        AssertFails(new(Wiring) { ["Adapter:Lines:TRST#:Pin"] = "AcBus1" }, "Adapter:Lines:TRST#");

    [Fact]
    public void FailsOnAZeroTck() =>
        AssertFails(new(Wiring) { ["Adapter:TckHz"] = "0" }, "Adapter:TckHz");

    [Fact]
    public void FailsOnANegativeIndex() =>
        AssertFails(new(Wiring) { ["Adapter:Device:Index"] = "-1" }, "Adapter:Device:Index");

    [Theory]
    [InlineData("Adapter:Tck")]
    [InlineData("Adapter:Device:SerialNumber")]
    [InlineData("Adapter:Lines:TRST#:Polarity")]
    [InlineData("Adapter:OutputEnable:Low")]
    public void FailsOnAnUnknownKey(string key) =>
        AssertFails(new(Wiring) { [key] = "1" }, key);

    private static FtdiAdapterOptions Read(Dictionary<string, string?> values) =>
        Ft232hAdapterKind.ReadOptions(new ConfigurationBuilder().AddInMemoryCollection(values).Build().GetSection("Adapter"));

    private static void AssertFails(Dictionary<string, string?> values, string key)
    {
        var error = Assert.Throws<InvalidDataException>(() => Read(values));
        Assert.Contains(key, error.Message, StringComparison.OrdinalIgnoreCase);
    }
}
