using OpenHdt.Hdt.Frames;

namespace OpenHdt.Session.Breakpoints;

/// <summary>
/// The four debug registers of each core. Set and cleared on a halted CPU. The list lives as long as the session;
/// a reset by the session clears it, a reset from outside (the BIOS early in POST) is not seen.
/// </summary>
public interface IBreakpointService
{
    IReadOnlyList<Breakpoint> List { get; }

    /// <summary>
    /// The same kind and address again returns the breakpoint already set. <paramref name="length"/>: 1 for
    /// <see cref="BreakpointKind.Execute"/>; 1, 2 or 4, the address aligned to it, for the others.
    /// </summary>
    /// <exception cref="ArgumentOutOfRangeException">A length, an alignment or a port that does not fit; an address
    /// beyond 32 bits on K7, or not canonical (bits 63:47 not equal) on K8.</exception>
    /// <exception cref="ArgumentException">A condition on anything but a write or an access.</exception>
    /// <param name="cores">A hardware breakpoint goes to one core or to all; null is all, as a debugger expects of a
    /// breakpoint. A software one is on every core and takes no mask.</param>
    /// <exception cref="InvalidOperationException">All four debug registers of a core of the mask are taken; the same
    /// kind and address is set on other cores.</exception>
    ValueTask<Breakpoint> SetAsync(BreakpointKind kind, ulong address, int length = 1, ValueCondition? condition = null,
        CoreSelection? cores = null, CancellationToken ct = default);

    /// <returns>False when no such breakpoint is set.</returns>
    ValueTask<bool> ClearAsync(BreakpointKind kind, ulong address, CancellationToken ct = default);

    ValueTask ClearAllAsync(CancellationToken ct = default);
}
