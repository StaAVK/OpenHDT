using OpenHdt.Bits;

namespace OpenHdt.Jtag.SoftTap.Primitives;

/// <summary>
/// What an adapter that only shifts bits can do. The methods only record work: all I/O happens when the adapter
/// flushes, and only then are the <see cref="BitTarget"/>s filled.
/// </summary>
public interface ITapPrimitives
{
    /// <summary>
    /// <paramref name="clocks"/> clocks (1..32), bit <c>i</c> of <paramref name="tms"/> is TMS of clock <c>i</c>, TDI held at
    /// <paramref name="tdi"/>. When <paramref name="tdo"/> is given it receives the TDO bit sampled on the first clock only:
    /// that clock leaves a Shift state and carries the last bit of a scan; the TDO of the other clocks is meaningless.
    /// </summary>
    void ClockTms(uint tms, int clocks, bool tdi, BitTarget? tdo = null);

    /// <summary>
    /// One clock with TMS = 0 per bit of <paramref name="tdi"/>, bit 0 first; when <paramref name="tdo"/> is given every
    /// sampled TDO bit goes there.
    /// </summary>
    void ShiftBits(BitString tdi, BitTarget? tdo = null);

    /// <summary><paramref name="clocks"/> clocks with TMS = 0 and no data (the TAP is in a state that ignores them).</summary>
    void Idle(int clocks);
}
