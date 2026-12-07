namespace OpenHdt.Jtag.Ftdi.Mpsse;

/// <summary>
/// TCK of the FT232H with the divide-by-5 prescaler off: 60 MHz / ((1 + divisor) × 2) = 30 MHz / (divisor + 1).
/// The divisor is rounded up, so TCK never exceeds the request: 15, 10, 7.5, 6, 5 MHz and so on.
/// </summary>
public static class MpsseClock
{
    public const int MaxHz = 30_000_000;

    /// <summary>The slowest TCK: 30 MHz / 65536, rounded up.</summary>
    public const int MinHz = 458;

    public static ushort Divisor(int hz)
    {
        if (hz < MinHz) 
            throw new ArgumentOutOfRangeException(nameof(hz), $"TCK below {MinHz} Hz is not possible");

        if (hz >= MaxHz) 
            return 0;
            
        return (ushort)((MaxHz + hz - 1) / hz - 1);
    }

    public static int Frequency(ushort divisor) => MaxHz / (divisor + 1);
}
