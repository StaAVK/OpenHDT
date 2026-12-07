using OpenHdt.Session.Memory;

namespace OpenHdt.Session.Breakpoints;

/// <summary>
/// An INT3 written for <paramref name="Point"/>: by the physical address and the PHYS_TYPE of the map at the time, since
/// the page tables and the map (the shadow, SMM) may change while the CPU runs, and the byte it replaced.
/// </summary>
internal sealed record SoftwareInsertion(Breakpoint Point, ulong Physical, HdtPhysType PhysType, byte Original);
