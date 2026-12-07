using System.Globalization;
using OpenHdt.Jtag.Ftdi.Config;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Jtag.Ftdi.Tests.Fakes;

/// <summary>Replays the GPIO writes logged by the FT232H model to see what happened to each line.</summary>
internal static class GpioReplay
{
    /// <summary>Outputs in the order they went from asserted to released.</summary>
    public static List<LineId> Releases(IEnumerable<string> events, FtdiAdapterOptions options)
    {
        var outputs = options.Lines.Where(l => l.Key.Direction == LineDirection.Output).ToList();
        var asserted = new Dictionary<LineId, bool>();
        var released = new List<LineId>();
        byte low = 0, high = 0;
        foreach (var e in events)
        {
            if (!TryParse(e, ref low, ref high)) continue;
            foreach (var (line, pin) in outputs)
            {
                bool now = pin.Logical(Level(pin.Pin, low, high));
                if (asserted.GetValueOrDefault(line) && !now) released.Add(line);
                asserted[line] = now;
            }
        }
        return released;
    }

    /// <summary>Pin values and directions after each GPIO event, in order.</summary>
    public static List<(byte Low, byte LowDir, byte High, byte HighDir)> States(IEnumerable<string> events)
    {
        var states = new List<(byte, byte, byte, byte)>();
        byte low = 0, lowDir = 0, high = 0, highDir = 0;
        foreach (var e in events)
        {
            var parts = e.Split(' ');
            if (parts[0] == "gpio-low") (low, lowDir) = (Hex(parts[1]), Hex(parts[2]));
            else if (parts[0] == "gpio-high") (high, highDir) = (Hex(parts[1]), Hex(parts[2]));
            else continue;
            states.Add((low, lowDir, high, highDir));
        }
        return states;
    }

    public static bool Level(FtdiPin pin, byte low, byte high) =>
        ((pin <= FtdiPin.AdBus7 ? low : high) >> ((int)pin & 7) & 1) != 0;

    private static bool TryParse(string e, ref byte low, ref byte high)
    {
        var parts = e.Split(' ');
        if (parts[0] == "gpio-low") low = Hex(parts[1]);
        else if (parts[0] == "gpio-high") high = Hex(parts[1]);
        else return false;
        return true;
    }

    private static byte Hex(string s) => byte.Parse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture);
}
