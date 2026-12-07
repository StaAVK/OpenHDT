namespace OpenHdt.Python.Breakpoints;

/// <summary>
/// A breakpoint of a slot, or a software one (<see cref="Slot"/> null). Without a condition <see cref="HasCondition"/>
/// is false and the value fields are zero. <see cref="Core"/>: the one core of a hardware breakpoint, null on every core.
/// </summary>
public sealed record ScriptBreakpoint(int? Slot, string Kind, ulong Address, int Length, bool HasCondition, uint Value, uint Mask,
    bool NotEqual, long Reported, long Skipped, int? Core = null);
