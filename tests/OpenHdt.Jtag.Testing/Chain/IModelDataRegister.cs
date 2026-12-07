using OpenHdt.Bits;

namespace OpenHdt.Jtag.Testing.Chain;

/// <summary>
/// A data register of a modelled node, selected by an instruction (<see cref="TapChainModel.Attach"/>). Values are LSB
/// first, bit 0 nearest to TDO: the bit shifted out first.
/// </summary>
public interface IModelDataRegister
{
    /// <summary>The register length in bits, at least 1.</summary>
    int Bits { get; }

    /// <summary>Capture-DR: what TDO will shift out, exactly <see cref="Bits"/> long.</summary>
    BitString Capture();

    /// <summary>Update-DR: the bits shifted in, <see cref="Bits"/> long.</summary>
    void Update(BitString value);
}
