using OpenHdt.Hdt.Frames;

namespace OpenHdt.Session.Breakpoints;

/// <summary>
/// A breakpoint in a debug register of the cores of <see cref="Cores"/>, or a software one (<see cref="Slot"/> null), which
/// is in memory and so on every core. <see cref="Address"/> is linear (in real mode segment*16 + offset, in long mode
/// 64 bits, canonical), or the port for <see cref="BreakpointKind.Io"/>.
/// </summary>
public sealed record Breakpoint(int? Slot, BreakpointKind Kind, ulong Address, int Length, ValueCondition? Condition, CoreSelection Cores)
{
    /// <summary>Stops let out to the caller.</summary>
    public long Reported { get; internal set; }

    /// <summary>Stops of a condition that did not hold: the CPU was let run again.</summary>
    public long Skipped { get; internal set; }

    /// <summary>The breakpoint is armed in that core.</summary>
    public bool IsOn(int core) => Cores.IsAll || (Cores.IsSingle && Cores.Core == core);
}
