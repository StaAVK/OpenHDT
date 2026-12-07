namespace OpenHdt.Jtag.Ftdi.Mpsse;

/// <summary>
/// MPSSE opcodes used by the adapter (FTDI AN_108). Data goes out on the falling edge of TCK and TDO is sampled on the
/// rising edge, LSB first, as JTAG expects.
/// </summary>
public static class MpsseOpcode
{
    /// <summary>Clock data bytes out, no read. Length (n - 1) as two bytes, then n bytes.</summary>
    public const byte ClockBytesOut = 0x19;

    /// <summary>Clock data bytes out and read TDO.</summary>
    public const byte ClockBytesInOut = 0x39;

    /// <summary>Clock 1..8 data bits out, no read. Length (n - 1), then one byte.</summary>
    public const byte ClockBitsOut = 0x1B;

    /// <summary>Clock 1..8 data bits out and read TDO; the answer has the bits in its upper n positions.</summary>
    public const byte ClockBitsInOut = 0x3B;

    /// <summary>Clock 1..7 bits to TMS; bit 7 of the data byte is held on TDI. Length (n - 1), then one byte.</summary>
    public const byte ClockTmsOut = 0x4B;

    /// <summary>Same as <see cref="ClockTmsOut"/> and read TDO; the first sample lands at bit 8 - n of the answer.</summary>
    public const byte ClockTmsInOut = 0x6B;

    /// <summary>Set ADBUS: value, then direction (1 = output).</summary>
    public const byte SetLowByte = 0x80;

    public const byte ReadLowByte = 0x81;

    /// <summary>Set ACBUS: value, then direction (1 = output).</summary>
    public const byte SetHighByte = 0x82;

    public const byte ReadHighByte = 0x83;

    public const byte LoopbackOff = 0x85;

    /// <summary>TCK divisor, low byte then high byte.</summary>
    public const byte SetDivisor = 0x86;

    /// <summary>Flush the answers to the host now instead of waiting for the latency timer.</summary>
    public const byte SendImmediate = 0x87;

    /// <summary>60 MHz base clock instead of 12 MHz.</summary>
    public const byte ClockDivideBy5Off = 0x8A;

    public const byte ThreePhaseClockingOff = 0x8D;

    /// <summary>Clock 1..8 TCK periods without data. Length (n - 1).</summary>
    public const byte ClockBits = 0x8E;

    /// <summary>Clock n × 8 TCK periods without data. Length (n - 1) as two bytes.</summary>
    public const byte ClockBytes = 0x8F;

    public const byte AdaptiveClockingOff = 0x97;

    /// <summary>Any invalid opcode is answered with 0xFA and the opcode; 0xAB is used to synchronise.</summary>
    public const byte BadCommand = 0xAB;

    /// <summary>First byte of the answer to an invalid opcode.</summary>
    public const byte BadCommandAnswer = 0xFA;
}
