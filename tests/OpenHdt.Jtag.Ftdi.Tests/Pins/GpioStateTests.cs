using OpenHdt.Jtag.Ftdi.Pins;

namespace OpenHdt.Jtag.Ftdi.Tests.Pins;

public sealed class GpioStateTests
{
    [Fact]
    public void JtagPinsAreSetUpFromTheStart()
    {
        var gpio = new GpioState();

        Assert.Equal(0x0B, gpio.LowDirection);      // TCK, TDI, TMS out; TDO in
        Assert.Equal(0x00, gpio.LowValue);
        Assert.False(gpio.Tms);
    }

    [Fact]
    public void TmsIsBitThreeOfTheLowByte()
    {
        var gpio = new GpioState { Tms = true };
        Assert.Equal(0x08, gpio.LowValue);

        gpio.Tms = false;
        Assert.Equal(0x00, gpio.LowValue);
    }

    [Fact]
    public void ChangingALineKeepsTheCurrentTmsLevel()
    {
        // the trap of 5.7: a line written between a move into Run-Test/Idle and idle clocks must not raise TMS
        var gpio = new GpioState { Tms = false };

        gpio.SetLevel(FtdiPin.AdBus5, true);

        Assert.False(gpio.Tms);
        Assert.Equal(0x20, gpio.LowValue);
    }

    [Theory]
    [InlineData(FtdiPin.AdBus0)]
    [InlineData(FtdiPin.AdBus1)]
    [InlineData(FtdiPin.AdBus2)]
    [InlineData(FtdiPin.AdBus3)]
    public void JtagPinsCannotBeUsedAsLines(FtdiPin pin)
    {
        var gpio = new GpioState();

        Assert.Throws<ArgumentException>(() => gpio.SetLevel(pin, true));
        Assert.Throws<ArgumentException>(() => gpio.SetDirection(pin, true));
    }

    [Fact]
    public void HighBytePinsGoToTheHighByte()
    {
        var gpio = new GpioState();

        gpio.SetLevel(FtdiPin.AcBus1, true);
        gpio.SetDirection(FtdiPin.AcBus1, true);

        Assert.Equal(0x02, gpio.HighValue);
        Assert.Equal(0x02, gpio.HighDirection);
        Assert.True(gpio.Level(FtdiPin.AcBus1));
        Assert.True(gpio.IsOutput(FtdiPin.AcBus1));
    }

    [Fact]
    public void RestStateOfTheBenchAdapter()
    {
        // TRST# and DBREQ# active low, SYS_RST# and OE active high
        var rest = GpioState.Rest(
        [
            new PinAssignment(FtdiPin.AdBus4, ActiveLow: true),
            new PinAssignment(FtdiPin.AdBus5, ActiveLow: true),
            new PinAssignment(FtdiPin.AcBus0, ActiveLow: false),
            new PinAssignment(FtdiPin.AcBus1, ActiveLow: false),
        ]);

        Assert.Equal(0x38, rest.LowValue);          // TMS high, TRST# and DBREQ# released (high)
        Assert.Equal(0x3B, rest.LowDirection);
        Assert.Equal(0x00, rest.HighValue);         // SYS_RST# released, OE off
        Assert.Equal(0x03, rest.HighDirection);
    }

    [Fact]
    public void CloneIsIndependent()
    {
        var gpio = new GpioState();
        var copy = gpio.Clone();

        copy.SetLevel(FtdiPin.AdBus7, true);

        Assert.False(gpio.Level(FtdiPin.AdBus7));
    }
}
