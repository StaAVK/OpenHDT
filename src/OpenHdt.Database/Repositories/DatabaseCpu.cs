namespace OpenHdt.Database.Repositories;

/// <summary>
/// A CPU found in the database: what it matches, its name, its HDT frame width, the IR length of its TAP and its AMD
/// family.
/// </summary>
public sealed record DatabaseCpu(uint Idcode, uint IdcodeMask, string Name, int FrameBits, int IrBits, int Family);
