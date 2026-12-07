namespace OpenHdt.Jtag.Testing.Chain;

/// <summary>
/// One device in a modelled JTAG chain. After Test-Logic-Reset the instruction is <see cref="IdcodeInstruction"/>, so the
/// first DR scan reads <see cref="Idcode"/>. The all-ones instruction and every unknown one select BYPASS.
/// </summary>
/// <param name="IrBits">IR length, 2..32. Capture-IR loads ...01, as the standard requires.</param>
/// <param name="Idcode">The 32-bit IDCODE.</param>
/// <param name="IdcodeInstruction">The instruction that selects IDCODE.</param>
/// <param name="DataRegisters">
/// Extra data registers: instruction → length in bits (1..64). Such a register captures the value written by its last
/// Update-DR, so a scan reads back what the scan before it wrote.
/// </param>
public sealed record ChainNodeDescription(
    int IrBits,
    uint Idcode,
    uint IdcodeInstruction = 1,
    IReadOnlyDictionary<uint, int>? DataRegisters = null);
