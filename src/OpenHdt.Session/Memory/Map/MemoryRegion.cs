namespace OpenHdt.Session.Memory.Map;

/// <summary>
/// Where the CPU itself reads at a physical address, and the PHYS_TYPE the debugger uses there, reading and writing
/// alike: it writes where the CPU reads, so what it wrote is seen. The same holds over [<see cref="Start"/>,
/// <see cref="End"/>), the page of 4 KiB of the address: every border of the map is aligned so.
/// </summary>
public sealed record MemoryRegion(
    ulong Start,
    ulong End,
    MemoryRule Rule,
    HdtMemoryDestination Destination,
    MemoryType Type,
    HdtPhysType PhysType)
{
    public override string ToString() => $"{Start:X}-{End - 1:X} {Rule}: {Destination} {Type}, PHYS_TYPE {PhysType.Value:X3}";
}
