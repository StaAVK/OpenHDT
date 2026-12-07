using OpenHdt.Jtag.Ftdi.Pins;

namespace OpenHdt.Jtag.Ftdi.Tests.Pins;

public sealed class PinAssignmentTests
{
    [Theory]
    [InlineData(false, true, true)]
    [InlineData(false, false, false)]
    [InlineData(true, true, false)]
    [InlineData(true, false, true)]
    public void PolarityWorksBothWays(bool activeLow, bool asserted, bool pinHigh)
    {
        var pin = new PinAssignment(FtdiPin.AdBus4, activeLow);

        Assert.Equal(pinHigh, pin.PinLevel(asserted));
        Assert.Equal(asserted, pin.Logical(pinHigh));
    }
}
