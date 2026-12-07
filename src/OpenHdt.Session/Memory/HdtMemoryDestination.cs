namespace OpenHdt.Session.Memory;

/// <summary>
/// Bit 6 of PHYS_TYPE (SRB 0x1C): where a memory request goes, as RdMem/WrMem of a fixed MTRR decide it for the CPU.
/// On a K8 DH_E6 with cache mode UC (2026-11-24) [H]: to DRAM, DRAM answers and the ROM above it too; to I/O, DRAM reads FF
/// and F0000 shows the ROM under the shadow. With cache mode WB the bit made no difference.
/// </summary>
public enum HdtMemoryDestination
{
    /// <summary>The I/O side: firmware ROM under its shadow, devices.</summary>
    Io = 0,

    /// <summary>The memory controller, by the address map.</summary>
    Dram = 1,
}
