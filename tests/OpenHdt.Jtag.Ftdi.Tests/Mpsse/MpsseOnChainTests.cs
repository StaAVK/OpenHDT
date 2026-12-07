using OpenHdt.Bits;
using OpenHdt.Jtag.Ftdi.Device;
using OpenHdt.Jtag.Ftdi.Mpsse;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.SoftTap.Primitives;
using OpenHdt.Jtag.Tap;
using OpenHdt.Jtag.Testing.Chain;
using OpenHdt.Jtag.Testing.Ftdi;

namespace OpenHdt.Jtag.Ftdi.Tests.Mpsse;

/// <summary>Hand-built MPSSE batches through the FT232H model into the chain model.</summary>
public sealed class MpsseOnChainTests
{
    private const uint Idcode = 0x1234_5679;
    private static readonly TimeSpan Timeout = TimeSpan.FromMilliseconds(10);

    [Fact]
    public void IdcodeReadWithTmsBytesAndBits()
    {
        var (port, transport) = Rig();
        var tdo = new BitStringBuilder(32);
        var batch = new MpsseBatch();
        batch.ClockTms(0b101_1111, 7, null);             // five TMS = 1 to Test-Logic-Reset, then 0 1: Run-Test/Idle, Select-DR
        batch.ClockTms(0b00, 2, null);                   // Capture-DR, Shift-DR
        batch.ShiftBytes(new byte[3], new BitTarget(tdo, 0));
        batch.ShiftBits(0, 7, new BitTarget(tdo, 24));
        batch.ClockTms(0b011, 3, new BitTarget(tdo, 31)); // last bit on the exit clock, then Update-DR, Run-Test/Idle

        transport.Exchange(batch);

        Assert.Equal(Idcode, tdo.ToBitString().ToUInt32());
        Assert.Equal(TapState.RunTestIdle, port.Chain.State);
    }

    [Fact]
    public void IdleClocksKeepTheTapInRunTestIdleWhenTmsStaysLow()
    {
        var (port, transport) = InRunTestIdle();
        var gpio = new GpioState { Tms = false };
        gpio.SetLevel(FtdiPin.AdBus5, true);
        gpio.SetDirection(FtdiPin.AdBus5, true);
        var batch = new MpsseBatch();
        batch.SetGpio(gpio);
        batch.Idle(1000);
        long before = port.Chain.Clocks;

        transport.Exchange(batch);

        Assert.Equal(TapState.RunTestIdle, port.Chain.State);
        Assert.Equal(1000, port.Chain.Clocks - before);
    }

    [Fact]
    public void AGpioWriteWithTmsHighWalksTheTapAwayDuringIdleClocks()
    {
        // a GPIO write that raises TMS before idle clocks, shown on the model: this is what GpioState.Tms prevents
        var (port, transport) = InRunTestIdle();
        var batch = new MpsseBatch();
        batch.SetGpio(new GpioState { Tms = true });
        batch.Idle(2);

        transport.Exchange(batch);

        Assert.Equal(TapState.SelectIrScan, port.Chain.State);
    }

    private static (FakeFtdiPort, MpsseTransport) Rig()
    {
        var port = new FakeFtdiPort(new TapChainModel(ChainDescription.SingleNode(5, Idcode)));
        port.Open(default);
        port.Configure(new FtdiPortOptions());
        return (port, new MpsseTransport(port, Timeout));
    }

    private static (FakeFtdiPort, MpsseTransport) InRunTestIdle()
    {
        var (port, transport) = Rig();
        var batch = new MpsseBatch();
        batch.ClockTms(0b01_1111, 6, null);              // Test-Logic-Reset, then Run-Test/Idle; TMS ends low
        transport.Exchange(batch);
        Assert.Equal(TapState.RunTestIdle, port.Chain.State);
        return (port, transport);
    }
}
