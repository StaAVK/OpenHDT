using OpenHdt.Mcp.Values;
using OpenHdt.Session.Breakpoints;

namespace OpenHdt.Mcp.Breakpoints;

/// <summary>
/// How a breakpoint reads in answers: <c>slot 0: write 0009FC00 length 4 == 12345678</c>, <c>software 0007FE00</c>;
/// a hardware one of one core says so: <c>slot 0 of core 1: execute 0007FE00 length 1</c>.
/// </summary>
internal static class BreakpointText
{
    public static string Describe(Breakpoint point)
    {
        if (point.Slot is null)
            return $"{point.Kind.ToString().ToLowerInvariant()} {Hex.Address(point.Address)}";

        var core = point.Cores.IsSingle ? $" of core {point.Cores.Core}" : "";
        var text = $"slot {point.Slot}{core}: {point.Kind.ToString().ToLowerInvariant()} {Hex.Address(point.Address)} length {point.Length}";
        if (point.Condition is not { } condition)
            return text;

        var mask = condition.Mask == uint.MaxValue ? "" : $" mask {condition.Mask:X8}";

        return $"{text} {(condition.NotEqual ? "!=" : "==")} {condition.Value:X8}{mask}";
    }
}
