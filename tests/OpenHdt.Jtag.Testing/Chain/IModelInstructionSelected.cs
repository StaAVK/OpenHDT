namespace OpenHdt.Jtag.Testing.Chain;

/// <summary>
/// A data register of a modelled node that acts when Update-IR selects it, before any DR scan: some TAPs do (a K7 enters
/// HDT on the HDT instruction alone).
/// </summary>
public interface IModelInstructionSelected
{
    /// <summary>Update-IR latched the instruction of this register.</summary>
    void Selected();
}
