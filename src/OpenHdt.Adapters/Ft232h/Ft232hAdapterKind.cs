using System.Globalization;
using Microsoft.Extensions.Configuration;
using OpenHdt.Adapters.Catalog;
using OpenHdt.Hdt.Jtag.Lines;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Ftdi.Adapter;
using OpenHdt.Jtag.Ftdi.Config;
using OpenHdt.Jtag.Ftdi.Device;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Adapters.Ft232h;

/// <summary>
/// An FT232H in MPSSE mode: the device, TCK, the pin of each line and the output enable of the level shifters, all
/// from the settings. Every key is checked: a typo inside the section is an error, not a silent default.
/// </summary>
public sealed class Ft232hAdapterKind : IAdapterKind
{
    // the lines an adapter may wire; any other name is a typo
    private static readonly LineId[] KnownLines =
        [StandardLines.Trst, StandardLines.Srst, HdtLines.DebugRequest, HdtLines.DebugReady];

    private static readonly string[] SectionKeys = ["Kind", "Device", "TckHz", "Lines", "OutputEnable"];
    private static readonly string[] DeviceKeys = ["Serial", "Description", "Index"];
    private static readonly string[] PinKeys = ["Pin", "ActiveLow"];

    public string Name => "Ft232h";

    public Func<IJtagAdapter> Create(IConfigurationSection adapter)
    {
        var options = ReadOptions(adapter);

        return () => new FtdiAdapter(options);
    }

    /// <summary>The FT232H options of the section, for the tests on the board that need <see cref="FtdiAdapter"/> itself.</summary>
    /// <exception cref="InvalidDataException">A setting is missing or wrong; the message names its key.</exception>
    public static FtdiAdapterOptions ReadOptions(IConfigurationSection adapter)
    {
        ArgumentNullException.ThrowIfNull(adapter);

        CheckKeys(adapter, SectionKeys);
        var outputEnable = ReadOptionalPin(adapter.GetSection("OutputEnable"));
        var lines = ReadLines(adapter.GetSection("Lines"), outputEnable);
        var defaults = new FtdiAdapterOptions();

        return new FtdiAdapterOptions
        {
            Device = ReadDevice(adapter.GetSection("Device")),
            TckHz = ReadPositive(adapter.GetSection("TckHz")) ?? defaults.TckHz,
            Lines = lines,
            OutputEnable = outputEnable,
        };
    }

    private static Dictionary<LineId, PinAssignment> ReadLines(IConfigurationSection section, PinAssignment? outputEnable)
    {
        var entries = section.GetChildren().ToList();
        if (entries.Count == 0)
            throw Error(section.Path, "is missing: the adapter has no lines");

        var lines = new Dictionary<LineId, PinAssignment>();
        foreach (var entry in entries)
        {
            var line = KnownLines.FirstOrDefault(l => string.Equals(l.Name, entry.Key, StringComparison.OrdinalIgnoreCase));
            if (line.Name is null)
                throw Error(entry.Path, $"is not a known line ({string.Join(", ", KnownLines.Select(l => l.Name))})");

            var pin = ReadPin(entry);
            if (outputEnable?.Pin == pin.Pin)
                throw Error(entry.Path, $"uses {pin.Pin}, the pin of OutputEnable");

            var other = lines.FirstOrDefault(l => l.Value.Pin == pin.Pin);
            if (other.Key.Name is not null)
                throw Error(entry.Path, $"uses {pin.Pin}, the pin of {other.Key.Name}");

            lines.Add(line, pin);
        }

        return lines;
    }

    private static PinAssignment? ReadOptionalPin(IConfigurationSection section) =>
        section.Exists() ? ReadPin(section) : null;

    private static PinAssignment ReadPin(IConfigurationSection section)
    {
        CheckKeys(section, PinKeys);
        var pin = section.GetSection("Pin");
        string? name = Enum.GetNames<FtdiPin>()
            .FirstOrDefault(n => string.Equals(n, pin.Value, StringComparison.OrdinalIgnoreCase));
        if (name is null)
            throw Error(pin.Path, $"'{pin.Value}' is not a pin of the FT232H (AdBus0..AdBus7, AcBus0..AcBus7)");

        var activeLow = section.GetSection("ActiveLow");
        if (!bool.TryParse(activeLow.Value, out bool low))
            throw Error(activeLow.Path, $"'{activeLow.Value}' is not true or false");

        return new PinAssignment(Enum.Parse<FtdiPin>(name), low);
    }

    private static FtdiDeviceSelector ReadDevice(IConfigurationSection section)
    {
        CheckKeys(section, DeviceKeys);

        return new(NullIfEmpty(section["Serial"]), NullIfEmpty(section["Description"]), ReadIndex(section.GetSection("Index")));
    }

    private static int? ReadIndex(IConfigurationSection section)
    {
        if (string.IsNullOrEmpty(section.Value))
            return null;

        if (!int.TryParse(section.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int index))
            throw Error(section.Path, $"'{section.Value}' is not an index of the driver list");

        return index;
    }

    private static int? ReadPositive(IConfigurationSection section)
    {
        if (string.IsNullOrEmpty(section.Value))
            return null;

        if (!int.TryParse(section.Value, NumberStyles.None, CultureInfo.InvariantCulture, out int value) || value == 0)
            throw Error(section.Path, $"'{section.Value}' is not a positive integer");

        return value;
    }

    private static void CheckKeys(IConfigurationSection section, string[] known)
    {
        var unknown = section.GetChildren()
            .FirstOrDefault(c => !known.Contains(c.Key, StringComparer.OrdinalIgnoreCase));
        if (unknown is not null)
            throw Error(unknown.Path, $"is not a setting of an FT232H adapter ({string.Join(", ", known)})");
    }

    // JSON null comes through the configuration as an empty string
    private static string? NullIfEmpty(string? value) => string.IsNullOrEmpty(value) ? null : value;

    private static InvalidDataException Error(string key, string message) => new($"{key} {message}");
}
