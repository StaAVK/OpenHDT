namespace OpenHdt.Session.Breakpoints;

/// <summary>
/// Checked by the debugger after the stop, not by the CPU: Data_Match of K7 is not exact [H]. The data under the
/// watch, its bytes little-endian, holds when <c>(data ^ Value) &amp; Mask</c> is 0, or is not 0 when <see cref="NotEqual"/>.
/// </summary>
public readonly record struct ValueCondition(uint Value, uint Mask = uint.MaxValue, bool NotEqual = false);
