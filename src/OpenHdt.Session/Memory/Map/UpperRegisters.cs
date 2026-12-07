namespace OpenHdt.Session.Memory.Map;

/// <summary>
/// The MSRs of the memory map above 1 MiB: eight pairs of variable MTRRs, two pairs of IORRs, TOP_MEM and TOP_MEM2 (0
/// on a CPU without it).
/// </summary>
internal sealed record UpperRegisters(
    IReadOnlyList<ulong> VariableBase,
    IReadOnlyList<ulong> VariableMask,
    IReadOnlyList<ulong> IorrBase,
    IReadOnlyList<ulong> IorrMask,
    ulong TopMem,
    ulong TopMem2);
