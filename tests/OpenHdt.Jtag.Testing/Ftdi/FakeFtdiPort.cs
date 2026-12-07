using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Ftdi.Device;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.Testing.Chain;

namespace OpenHdt.Jtag.Testing.Ftdi;

/// <summary>
/// An FT232H in MPSSE mode with a <see cref="TapChainModel"/> behind it. It decodes the command stream as the chip does
/// (FTDI AN_108) and clocks the chain with it. Data commands clock with TMS at whatever level the TMS pin has, as the chip
/// does, so a GPIO write that raises TMS before idle clocks moves the modelled TAP.
/// </summary>
public sealed class FakeFtdiPort(TapChainModel chain) : IFtdiPort
{
    private const int TmsPin = 3;
    private const int TdiPin = 1;

    private readonly Queue<byte> _rx = new();
    private byte _lowValue, _lowDirection, _highValue, _highDirection;
    private bool _mpsse;

    public TapChainModel Chain { get; } = chain;

    public bool IsOpen { get; private set; }

    /// <summary>Levels driven from outside on input pins (true = high).</summary>
    public Dictionary<FtdiPin, bool> Inputs { get; } = [];

    /// <summary>
    /// The level of an input pin from a model of the target (true = high); <c>null</c> falls back to <see cref="Inputs"/>.
    /// Every sample of the pin calls it, so a model can count reads as time.
    /// </summary>
    public Func<FtdiPin, bool?>? InputLevel { get; set; }

    /// <summary>Called when a GPIO write changes the level of an output pin (true = high).</summary>
    public Action<FtdiPin, bool>? OutputChanged { get; set; }

    /// <summary>Ordered log: "open", "configure", "gpio-low VV DD", "gpio-high VV DD", "close" (values and directions in hex).</summary>
    public List<string> Events { get; } = [];

    /// <summary>Every Write call, as sent.</summary>
    public List<byte[]> Writes { get; } = [];

    public ushort Divisor { get; private set; }

    /// <summary>
    /// When set, a write whose answers exceed this many bytes gets no answer at all. The FT232H of the bench behaves like
    /// this: 438 answer bytes come back, 444 do not (2026-10-27).
    /// </summary>
    public int? AnswerLimit { get; set; }

    /// <summary>Starts the model as a killed process leaves the chip: still in MPSSE mode with these pins.</summary>
    public void LeaveInMpsse(byte lowValue, byte lowDirection, byte highValue, byte highDirection)
    {
        _mpsse = true;
        (_lowValue, _lowDirection, _highValue, _highDirection) = (lowValue, lowDirection, highValue, highDirection);
    }

    /// <summary>Bytes the chip still holds from before, as after an interrupted session.</summary>
    public void AddStaleAnswer(params byte[] bytes)
    {
        foreach (var b in bytes) _rx.Enqueue(b);
    }

    /// <summary>What a probe on the pin would see: the driven level for an output, the external level for an input.</summary>
    public bool PinLevel(FtdiPin pin)
    {
        int bit = (int)pin & 7;
        bool low = pin <= FtdiPin.AdBus7;
        byte direction = low ? _lowDirection : _highDirection;
        byte value = low ? _lowValue : _highValue;
        return (direction >> bit & 1) != 0
            ? (value >> bit & 1) != 0
            : InputLevel?.Invoke(pin) ?? Inputs.GetValueOrDefault(pin);
    }

    public bool IsOutput(FtdiPin pin) => ((pin <= FtdiPin.AdBus7 ? _lowDirection : _highDirection) >> ((int)pin & 7) & 1) != 0;

    public void Open(FtdiDeviceSelector device)
    {
        IsOpen = true;
        Events.Add("open");
    }

    public bool IsMpsseActive()
    {
        Require();

        return _mpsse;
    }

    public void Configure(FtdiPortOptions options)
    {
        Require();
        // a chip reset releases every pin
        _mpsse = true;
        _lowValue = _lowDirection = _highValue = _highDirection = 0;
        _rx.Clear();
        Events.Add("configure");
    }

    public void Purge() => _rx.Clear();

    public void Close()
    {
        if (!IsOpen) return;
        IsOpen = false;
        _mpsse = false;
        _lowDirection = _highDirection = 0;
        Events.Add("close");
    }

    public void Dispose() => Close();

    public void Write(ReadOnlySpan<byte> data)
    {
        Require();
        Writes.Add(data.ToArray());
        if (!_mpsse) return;

        var answers = new List<byte>();
        int i = 0;
        while (i < data.Length) i = Execute(data, i, answers);

        if (AnswerLimit is { } limit && answers.Count > limit) return;
        foreach (var b in answers) _rx.Enqueue(b);
    }

    public int Read(Span<byte> buffer, TimeSpan timeout)
    {
        Require();
        int n = 0;
        while (n < buffer.Length && _rx.Count > 0) buffer[n++] = _rx.Dequeue();
        return n;
    }

    // executes the command at data[i]; returns the index of the next one
    private int Execute(ReadOnlySpan<byte> data, int i, List<byte> answers)
    {
        byte op = data[i];
        switch (op)
        {
            case 0x19 or 0x39:
            {
                int n = data[i + 1] + (data[i + 2] << 8) + 1;
                for (int k = 0; k < n; k++)
                {
                    byte answer = ShiftByte(data[i + 3 + k]);
                    if (op == 0x39) answers.Add(answer);
                }
                return i + 3 + n;
            }
            case 0x1B or 0x3B:
            {
                int n = data[i + 1] + 1;
                byte answer = 0;
                for (int k = 0; k < n; k++)
                {
                    bool tdo = ClockData((data[i + 2] >> k & 1) != 0);
                    answer = (byte)(answer >> 1 | (tdo ? 0x80 : 0));
                }
                if (op == 0x3B) answers.Add(answer);
                return i + 3;
            }
            case 0x4B or 0x6B:
            {
                int n = data[i + 1] + 1;
                byte bits = data[i + 2];
                SetLowBit(TdiPin, (bits & 0x80) != 0);
                byte answer = 0;
                for (int k = 0; k < n; k++)
                {
                    bool tms = (bits >> k & 1) != 0;
                    SetLowBit(TmsPin, tms);
                    bool tdo = Chain.Clock(tms, (bits & 0x80) != 0);
                    answer = (byte)(answer >> 1 | (tdo ? 0x80 : 0));
                }
                if (op == 0x6B) answers.Add(answer);
                return i + 3;
            }
            case 0x80:
            {
                var before = OutputLevels(lowByte: true);
                (_lowValue, _lowDirection) = (data[i + 1], data[i + 2]);
                Events.Add($"gpio-low {_lowValue:X2} {_lowDirection:X2}");
                ReportOutputs(lowByte: true, before);
                return i + 3;
            }
            case 0x82:
            {
                var before = OutputLevels(lowByte: false);
                (_highValue, _highDirection) = (data[i + 1], data[i + 2]);
                Events.Add($"gpio-high {_highValue:X2} {_highDirection:X2}");
                ReportOutputs(lowByte: false, before);
                return i + 3;
            }
            case 0x81:
                answers.Add(Sample(lowByte: true));
                return i + 1;
            case 0x83:
                answers.Add(Sample(lowByte: false));
                return i + 1;
            case 0x86:
                Divisor = (ushort)(data[i + 1] | data[i + 2] << 8);
                return i + 3;
            case 0x8E:
                ClockOnly(data[i + 1] + 1);
                return i + 2;
            case 0x8F:
                ClockOnly((data[i + 1] + (data[i + 2] << 8) + 1) * 8);
                return i + 3;
            case 0x85 or 0x87 or 0x8A or 0x8D or 0x97:
                return i + 1;
            default:
                // the chip answers an opcode it does not know with 0xFA and the opcode
                answers.Add(0xFA);
                answers.Add(op);
                return i + 1;
        }
    }

    private byte ShiftByte(byte tdi)
    {
        byte answer = 0;
        for (int k = 0; k < 8; k++)
            if (ClockData((tdi >> k & 1) != 0)) answer |= (byte)(1 << k);
        return answer;
    }

    // data commands do not drive TMS: it stays at the level of the TMS pin
    private bool ClockData(bool tdi)
    {
        SetLowBit(TdiPin, tdi);
        return Chain.Clock(TmsLevel, tdi);
    }

    private void ClockOnly(int clocks)
    {
        for (int k = 0; k < clocks; k++) Chain.Clock(TmsLevel, (_lowValue >> TdiPin & 1) != 0);
    }

    private bool TmsLevel => (_lowValue >> TmsPin & 1) != 0;

    private void SetLowBit(int bit, bool on) =>
        _lowValue = on ? (byte)(_lowValue | 1 << bit) : (byte)(_lowValue & ~(1 << bit));

    // the level of every output pin of one byte; null for an input
    private bool?[] OutputLevels(bool lowByte)
    {
        var levels = new bool?[8];
        for (int bit = 0; bit < 8; bit++)
        {
            var pin = (FtdiPin)(bit + (lowByte ? 0 : 8));
            if (IsOutput(pin))
                levels[bit] = PinLevel(pin);
        }

        return levels;
    }

    // reports every output pin a GPIO write changed; a listener picks the pins it cares about. TMS and TDI changed by
    // shift commands are not reported
    private void ReportOutputs(bool lowByte, bool?[] before)
    {
        if (OutputChanged is null)
            return;

        var after = OutputLevels(lowByte);
        for (int bit = 0; bit < 8; bit++)
        {
            if (after[bit] is { } level && before[bit] != level)
                OutputChanged((FtdiPin)(bit + (lowByte ? 0 : 8)), level);
        }
    }

    // pin levels as a read command returns them: outputs as driven, inputs as driven from outside
    private byte Sample(bool lowByte)
    {
        byte result = 0;
        for (int bit = 0; bit < 8; bit++)
        {
            var pin = (FtdiPin)(bit + (lowByte ? 0 : 8));
            if (PinLevel(pin)) result |= (byte)(1 << bit);
        }
        return result;
    }

    private void Require()
    {
        if (!IsOpen) throw new JtagAdapterException(JtagAdapterError.NotOpen, "the FTDI device is not open");
    }
}
