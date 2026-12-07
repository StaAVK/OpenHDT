using OpenHdt.Bits;
using OpenHdt.Jtag.SoftTap.Primitives;

namespace OpenHdt.Jtag.SoftTap.Tests.Fakes;

/// <summary>Logs every primitive call as text, so tests can compare the exact sequence.</summary>
internal sealed class RecordingPrimitives : ITapPrimitives
{
    public List<string> Calls { get; } = [];

    public void ClockTms(uint tms, int clocks, bool tdi, BitTarget? tdo = null) =>
        Calls.Add($"tms {Bin(tms, clocks)} tdi={(tdi ? 1 : 0)}{Target(tdo)}");

    public void ShiftBits(BitString tdi, BitTarget? tdo = null) =>
        Calls.Add($"shift {tdi.Length}{Target(tdo)}");

    public void Idle(int clocks) => Calls.Add($"idle {clocks}");

    // clock 0 first, as the bits go out on the wire
    private static string Bin(uint tms, int clocks) =>
        string.Concat(Enumerable.Range(0, clocks).Select(i => (tms >> i & 1) == 1 ? '1' : '0'));

    private static string Target(BitTarget? tdo) => tdo is { } t ? $" tdo@{t.BitOffset}" : "";
}
