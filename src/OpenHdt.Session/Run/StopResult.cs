using OpenHdt.Session.Breakpoints;

namespace OpenHdt.Session.Run;

/// <summary>
/// Where the CPU stopped by itself and, when a breakpoint or a step did it, which one and on which core: <see cref="At"/>
/// is that core's; with no core known (a halt, a stop of no breakpoint) it is core 0's and <see cref="Core"/> is null.
/// </summary>
public sealed record StopResult(CodeAddress At, Breakpoint? Hit, int? Core = null);
