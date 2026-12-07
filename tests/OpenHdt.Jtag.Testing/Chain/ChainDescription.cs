namespace OpenHdt.Jtag.Testing.Chain;

/// <summary>
/// A modelled JTAG chain. Numbered as in HDT: node 0 is nearest to TDI, node N - 1 nearest to TDO,
/// so the bits of node N - 1 come out first.
/// </summary>
public sealed record ChainDescription(IReadOnlyList<ChainNodeDescription> Nodes)
{
    public static ChainDescription SingleNode(int irBits, uint idcode, uint idcodeInstruction = 1) =>
        new([new ChainNodeDescription(irBits, idcode, idcodeInstruction)]);
}
