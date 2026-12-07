namespace OpenHdt.Jtag.SoftTap.Tap;

/// <summary>A TMS sequence: bit <c>i</c> of <see cref="Bits"/> is the TMS level of clock <c>i</c>.</summary>
public readonly record struct TmsPath(int Length, uint Bits);
