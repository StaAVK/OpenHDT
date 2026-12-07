using System.Runtime.InteropServices;
using OpenHdt.Jtag.Ftdi.Pins;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SoftTap.Primitives;

namespace OpenHdt.Jtag.Ftdi.Mpsse;

/// <summary>
/// The command bytes of one USB transfer and where each answer byte goes. No I/O: the transport sends
/// <see cref="Commands"/>, reads <see cref="AnswerBytes"/> bytes back and hands them to <see cref="Decode"/>, which
/// puts every bit where the primitive asked for it. Answers come back in the order the reading commands were queued.
/// </summary>
public sealed class MpsseBatch
{
    public const int MaxShiftBytes = 65536;
    public const int MaxIdleBytes = 65536;

    private readonly List<byte> _commands = [];
    private readonly List<Answer> _answers = [];

    public int CommandBytes => _commands.Count;

    public int AnswerBytes { get; private set; }

    public ReadOnlySpan<byte> Commands => CollectionsMarshal.AsSpan(_commands);

    public bool IsEmpty => _commands.Count == 0;

    /// <summary>
    /// 1..7 TMS clocks: bit <c>i</c> of <paramref name="tmsTdi"/> is TMS of clock <c>i</c>, bit 7 is TDI during all of them.
    /// <paramref name="tdo"/> receives the TDO bit of the first clock only (ITapPrimitives.ClockTms).
    /// </summary>
    public void ClockTms(byte tmsTdi, int clocks, BitTarget? tdo)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(clocks, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(clocks, 7);
        Add(tdo is null ? MpsseOpcode.ClockTmsOut : MpsseOpcode.ClockTmsInOut, (byte)(clocks - 1), tmsTdi);
        
        if (tdo is { } target) 
            Expect(new Answer(AnswerKind.TmsFirstBit, 1, clocks, target, null, default));
    }

    /// <summary>Whole bytes with TMS = 0 (1..65536); every TDO bit goes to <paramref name="tdo"/> when given.</summary>
    public void ShiftBytes(ReadOnlySpan<byte> tdi, BitTarget? tdo)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(tdi.Length, 1, nameof(tdi));
        ArgumentOutOfRangeException.ThrowIfGreaterThan(tdi.Length, MaxShiftBytes, nameof(tdi));
        int n = tdi.Length - 1;
        Add(tdo is null ? MpsseOpcode.ClockBytesOut : MpsseOpcode.ClockBytesInOut, (byte)n, (byte)(n >> 8));
        _commands.AddRange(tdi);

        if (tdo is { } target) 
            Expect(new Answer(AnswerKind.Bytes, tdi.Length, tdi.Length * 8, target, null, default));
    }

    /// <summary>1..8 bits of one byte with TMS = 0, LSB first.</summary>
    public void ShiftBits(byte tdi, int bits, BitTarget? tdo)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(bits, 1);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(bits, 8);
        Add(tdo is null ? MpsseOpcode.ClockBitsOut : MpsseOpcode.ClockBitsInOut, (byte)(bits - 1), tdi);
        if (tdo is { } target) 
            Expect(new Answer(AnswerKind.Bits, 1, bits, target, null, default));
    }

    /// <summary>
    /// TCK clocks without data: 0x8F for whole bytes of clocks, 0x8E for the rest. TMS keeps the level it has, which is 0
    /// in every state where idle clocks are allowed.
    /// </summary>
    public void Idle(int clocks)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(clocks, 1);
        int bytes = clocks >> 3;
        while (bytes > 0)
        {
            int n = Math.Min(bytes, MaxIdleBytes) - 1;
            Add(MpsseOpcode.ClockBytes, (byte)n, (byte)(n >> 8));
            bytes -= n + 1;
        }
        int bits = clocks & 7;
        if (bits > 0) 
            Add(MpsseOpcode.ClockBits, (byte)(bits - 1));
    }

    /// <summary>Writes both GPIO bytes as <paramref name="state"/> has them now.</summary>
    public void SetGpio(GpioState state)
    {
        Add(MpsseOpcode.SetLowByte, state.LowValue, state.LowDirection);
        Add(MpsseOpcode.SetHighByte, state.HighValue, state.HighDirection);
    }

    /// <summary>Reads the GPIO byte of <paramref name="pin"/>; the logical level goes to <paramref name="target"/>.</summary>
    public void ReadPin(PinAssignment pin, ReadLineCommand target)
    {
        Add(pin.Pin <= FtdiPin.AdBus7 ? MpsseOpcode.ReadLowByte : MpsseOpcode.ReadHighByte);
        Expect(new Answer(AnswerKind.Pin, 1, 0, default, target, pin));
    }

    public void SetDivisor(ushort divisor) => Add(MpsseOpcode.SetDivisor, (byte)divisor, (byte)(divisor >> 8));

    /// <summary>The engine settings JTAG needs: 60 MHz base clock, no adaptive or three-phase clocking, no loopback.</summary>
    public void ConfigureEngine()
    {
        Add(MpsseOpcode.ClockDivideBy5Off);
        Add(MpsseOpcode.AdaptiveClockingOff);
        Add(MpsseOpcode.ThreePhaseClockingOff);
        Add(MpsseOpcode.LoopbackOff);
    }

    /// <summary>Puts every answer byte where its command asked for it.</summary>
    public void Decode(ReadOnlySpan<byte> answers)
    {
        if (answers.Length < AnswerBytes)
            throw new ArgumentException($"expected {AnswerBytes} answer bytes, got {answers.Length}", nameof(answers));
        int at = 0;
        foreach (var answer in _answers)
        {
            var bytes = answers.Slice(at, answer.Length);
            switch (answer.Kind)
            {
                case AnswerKind.TmsFirstBit:
                    // TDO bits enter the answer byte from the top: after n clocks the first one sits at bit 8 - n
                    answer.Target.Set(0, (bytes[0] >> (8 - answer.Bits) & 1) != 0);
                    break;
                case AnswerKind.Bits:
                    for (int i = 0; i < answer.Bits; i++) answer.Target.Set(i, (bytes[0] >> (8 - answer.Bits + i) & 1) != 0);
                    break;
                case AnswerKind.Bytes:
                    answer.Target.Buffer.Write(answer.Target.BitOffset, bytes, bytes.Length * 8);
                    break;
                case AnswerKind.Pin:
                    bool high = (bytes[0] >> ((int)answer.Pin.Pin & 7) & 1) != 0;
                    answer.Line!.SetLevel(answer.Pin.Logical(high));
                    break;
            }
            at += answer.Length;
        }
    }

    public void Clear()
    {
        _commands.Clear();
        _answers.Clear();
        AnswerBytes = 0;
    }

    private void Add(byte opcode) => _commands.Add(opcode);

    private void Add(byte opcode, byte a)
    {
        _commands.Add(opcode);
        _commands.Add(a);
    }

    private void Add(byte opcode, byte a, byte b)
    {
        _commands.Add(opcode);
        _commands.Add(a);
        _commands.Add(b);
    }

    private void Expect(Answer answer)
    {
        _answers.Add(answer);
        AnswerBytes += answer.Length;
    }

    private enum AnswerKind
    {
        TmsFirstBit,
        Bits,
        Bytes,
        Pin,
    }

    private readonly record struct Answer(AnswerKind Kind, int Length, int Bits, BitTarget Target, ReadLineCommand? Line, PinAssignment Pin);
}
