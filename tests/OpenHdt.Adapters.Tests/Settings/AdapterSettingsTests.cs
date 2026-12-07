using OpenHdt.Adapters.Catalog;
using OpenHdt.Adapters.Ft232h;
using OpenHdt.Adapters.Settings;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Jtag.Ftdi.Adapter;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Adapters.Tests.Settings;

/// <summary>
/// The file and the OPENHDT_* variables. One class, so that its tests do not run in parallel: the variable it sets is
/// seen by the whole process.
/// </summary>
public sealed class AdapterSettingsTests : IDisposable
{
    private const string TckVariable = AdapterSettings.EnvironmentPrefix + "Adapter__TckHz";

    private const string Minimal =
        """{ "Adapter": { "Kind": "Ft232h", "TckHz": 10000000, "Lines": { "TRST#": { "Pin": "AdBus4", "ActiveLow": true } } } }""";

    private readonly string _directory = Directory.CreateTempSubdirectory("openhdt-adapter-").FullName;

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(TckVariable, null);
        Directory.Delete(_directory, recursive: true);
    }

    [Fact]
    public void TheFileOfTheRepositoryHoldsTheFt232hOfTheBench()
    {
        // the copy next to the tests is the file of the repository
        Assert.True(File.Exists(AdapterSettings.FilePath), AdapterSettings.FilePath);
        var configuration = AdapterSettings.Load(AdapterSettings.FilePath);
        var options = Ft232hAdapterKind.ReadOptions(configuration.GetSection(AdapterCatalog.Section));

        Assert.Equal("Ft232h", configuration["Adapter:Kind"]);
        Assert.Equal(new PinAssignment(FtdiPin.AdBus4, true), options.Lines[StandardLines.Trst]);
        Assert.Equal(new PinAssignment(FtdiPin.AdBus5, true), options.Lines[HdtLines.DebugRequest]);
        Assert.Equal(new PinAssignment(FtdiPin.AdBus6, false), options.Lines[HdtLines.DebugReady]);
        Assert.Equal(new PinAssignment(FtdiPin.AcBus0, false), options.Lines[StandardLines.Srst]);
        Assert.Equal(4, options.Lines.Count);
        Assert.Equal(new PinAssignment(FtdiPin.AcBus1, false), options.OutputEnable);
        Assert.Equal(10_000_000, options.TckHz);
        Assert.Null(options.Device.Serial);
        Assert.Null(options.Device.Description);
        Assert.Null(options.Device.Index);
    }

    [Fact]
    public void LoadsTheAdapterOfTheFile() =>
        Assert.IsType<FtdiAdapter>(AdapterSettings.LoadAdapter(Write(Minimal))());

    [Fact]
    public void FailsWithoutTheFile()
    {
        string path = Path.Combine(_directory, AdapterSettings.FileName);

        var error = Assert.Throws<FileNotFoundException>(() => AdapterSettings.LoadAdapter(path));
        Assert.Contains(path, error.Message);
    }

    [Fact]
    public void AVariableOverridesTheFile()
    {
        string path = Write(Minimal);
        Environment.SetEnvironmentVariable(TckVariable, "5000000");

        var section = AdapterSettings.Load(path).GetSection(AdapterCatalog.Section);

        Assert.Equal(5_000_000, Ft232hAdapterKind.ReadOptions(section).TckHz);
    }

    [Fact]
    public void AnErrorNamesTheFileAndTheKey()
    {
        string path = Write("""{ "Adapter": { "Kind": "Ft232h", "Lines": { "TRST#": { "Pin": "AdBus9", "ActiveLow": true } } } }""");

        var error = Assert.Throws<InvalidDataException>(() => AdapterSettings.LoadAdapter(path));
        Assert.Contains(path, error.Message);
        Assert.Contains("Adapter:Lines:TRST#:Pin", error.Message);
    }

    private string Write(string json)
    {
        string path = Path.Combine(_directory, AdapterSettings.FileName);
        File.WriteAllText(path, json);

        return path;
    }
}
