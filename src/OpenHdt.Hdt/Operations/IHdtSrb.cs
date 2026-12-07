namespace OpenHdt.Hdt.Operations;

/// <summary>
/// SRBs by number, one 32-bit SRB per operation. A wider register made of two SRBs is the business
/// of the layer that knows its width.
/// </summary>
public interface IHdtSrb
{
    ValueTask<ulong> ReadSrbAsync(uint number, CancellationToken ct = default);

    ValueTask WriteSrbAsync(uint number, ulong value, CancellationToken ct = default);
}
