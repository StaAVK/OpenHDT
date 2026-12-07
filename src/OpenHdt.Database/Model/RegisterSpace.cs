namespace OpenHdt.Database.Model;

/// <summary>
/// Where a register lives. The numbers of HDT's RegClass differ between versions; the converter maps them.
/// Stored by name.
/// </summary>
public enum RegisterSpace
{
    Gpr,
    Srb,
    Msr,
    ApicLocal,
    ApicIo,
    CpuId,
}
