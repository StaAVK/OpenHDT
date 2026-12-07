namespace OpenHdt.Jtag.Ftdi.Pins;

/// <summary>
/// Levels and directions of ADBUS and ACBUS as the next SET command will write them. Command 0x80 writes all eight ADBUS
/// pins at once, TMS (ADBUS3) included, so the current TMS level is part of the state: writing the idle level TMS = 1
/// between a move into Run-Test/Idle and idle clocks would walk the TAP to Select-DR.
/// </summary>
public sealed class GpioState
{
    // TCK (ADBUS0), TDI (ADBUS1) and TMS (ADBUS3) are outputs, TDO (ADBUS2) an input; TCK idles low
    private const byte JtagDirections = 0b0000_1011;
    private const byte TmsBit = 0b0000_1000;
    private const byte JtagPins = 0b0000_1111;

    private byte _lowValue;
    private byte _lowDirection = JtagDirections;

    public byte LowValue => _lowValue;

    public byte LowDirection => _lowDirection;

    public byte HighValue { get; private set; }

    public byte HighDirection { get; private set; }

    /// <summary>The level TMS stays at between TMS commands (the last bit clocked).</summary>
    public bool Tms
    {
        get => (_lowValue & TmsBit) != 0;
        set => _lowValue = value ? (byte)(_lowValue | TmsBit) : (byte)(_lowValue & ~TmsBit);
    }

    /// <summary>
    /// The resting state: JTAG pins as the engine needs them with TMS = 1, every given output driven to its released level.
    /// The output enable of the level translators is passed like any output: released means disabled.
    /// This is what the pins must look like before the chip is reset or closed.
    /// </summary>
    public static GpioState Rest(IEnumerable<PinAssignment> outputs)
    {
        var state = new GpioState { Tms = true };
        foreach (var output in outputs)
        {
            state.SetLevel(output.Pin, output.PinLevel(asserted: false));
            state.SetDirection(output.Pin, output: true);
        }
        return state;
    }

    public GpioState Clone() => (GpioState)MemberwiseClone();

    /// <summary>The level last set for a pin (not read back from the chip).</summary>
    public bool Level(FtdiPin pin) => (Value(pin) >> Bit(pin) & 1) != 0;

    public bool IsOutput(FtdiPin pin) => (Direction(pin) >> Bit(pin) & 1) != 0;

    public void SetLevel(FtdiPin pin, bool high)
    {
        RequireFree(pin);
        if (IsLow(pin)) _lowValue = With(_lowValue, Bit(pin), high);
        else HighValue = With(HighValue, Bit(pin), high);
    }

    public void SetDirection(FtdiPin pin, bool output)
    {
        RequireFree(pin);
        if (IsLow(pin)) _lowDirection = With(_lowDirection, Bit(pin), output);
        else HighDirection = With(HighDirection, Bit(pin), output);
    }

    private byte Value(FtdiPin pin) => IsLow(pin) ? _lowValue : HighValue;

    private byte Direction(FtdiPin pin) => IsLow(pin) ? _lowDirection : HighDirection;

    private static bool IsLow(FtdiPin pin) => pin <= FtdiPin.AdBus7;

    private static int Bit(FtdiPin pin) => (int)pin & 7;

    private static byte With(byte value, int bit, bool on) => on ? (byte)(value | 1 << bit) : (byte)(value & ~(1 << bit));

    private static void RequireFree(FtdiPin pin)
    {
        if (IsLow(pin) && (JtagPins >> Bit(pin) & 1) != 0)
            throw new ArgumentException($"{pin} belongs to the JTAG engine", nameof(pin));
    }
}
