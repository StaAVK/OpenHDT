namespace OpenHdt.Python.Run;

/// <summary>
/// Where the CPU stopped. <see cref="WasRunning"/> and <see cref="LeftHdt"/> are those of a halt; <see cref="Kind"/> is
/// the kind of the breakpoint that stopped it and <see cref="Slot"/> its slot (null for a software one), both null
/// without a breakpoint; <see cref="Core"/> the core it stopped, null when none is known (a halt), <see cref="At"/> then
/// being core 0's.
/// </summary>
public sealed record ScriptStop(ScriptAddress At, bool WasRunning, bool LeftHdt, int? Slot, string? Kind = null, int? Core = null);
