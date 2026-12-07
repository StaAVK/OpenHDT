namespace OpenHdt.Session.Memory;

/// <summary>
/// What a memory access of HDT is, as SRB PHYS_TYPE (Upper 4 bits Phys Addr, 0x1C) holds it: where it goes and the
/// way it treats the CPU cache. Nothing is refused: a value that hangs the CPU goes into the register as it is (see
/// <see cref="HdtCacheMode"/>).
/// </summary>
public readonly record struct HdtPhysType(HdtMemoryDestination Destination, HdtCacheMode Cache)
{
    /// <summary>
    /// DRAM, write-back: what the CPU itself sees, the lines it holds dirty included. The register held this value
    /// before the debugger touched it on a K8 DH_E6 (2026-11-24) [H].
    /// </summary>
    public static HdtPhysType Default { get; } = new(HdtMemoryDestination.Dram, HdtCacheMode.Wb);

    /// <summary>The value of SRB 0x1C.</summary>
    public ulong Value => (ulong)Destination << 6 | (ulong)Cache << 7;

    public override string ToString() => $"{Destination} {Cache} ({Value:X3})";
}
