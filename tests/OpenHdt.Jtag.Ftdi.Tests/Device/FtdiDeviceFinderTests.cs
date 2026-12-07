using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Ftdi.Device;

namespace OpenHdt.Jtag.Ftdi.Tests.Device;

public sealed class FtdiDeviceFinderTests
{
    private static FtdiDeviceInfo Device(int index, uint type = FtdiDeviceFinder.TypeFt232H) => new(index, type, "S" + index, "x");

    [Fact]
    public void PicksTheDeviceWithTheAdapterProductDescription()
    {
        var chosen = FtdiDeviceFinder.Select([Device(0), Device(1), Device(2)], d => d.Index == 1 ? "OpenHDT" : "LPCEmu");

        Assert.Equal(1, chosen.Index);
    }

    [Fact]
    public void IgnoresOtherChipTypes()
    {
        var chosen = FtdiDeviceFinder.Select([Device(0, type: 6), Device(1)], _ => "OpenHDT");

        Assert.Equal(1, chosen.Index);
    }

    [Fact]
    public void ListsWhatWasFoundWhenNothingMatches()
    {
        var e = Assert.Throws<JtagAdapterException>(() =>
            FtdiDeviceFinder.Select([Device(0), Device(1)], d => d.Index == 0 ? "LPCEmu" : null));

        Assert.Equal(JtagAdapterError.OpenFailed, e.Error);
        Assert.Contains("LPCEmu", e.Message);
        Assert.Contains("busy", e.Message);
    }

    [Fact]
    public void FailsWhenThereAreNoDevices()
    {
        var e = Assert.Throws<JtagAdapterException>(() => FtdiDeviceFinder.Select([], _ => null));

        Assert.Contains("plugged in", e.Message);
    }
}
