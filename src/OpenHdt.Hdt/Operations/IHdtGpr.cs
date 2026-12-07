namespace OpenHdt.Hdt.Operations;

/// <summary>GPRs by their HDT number.</summary>
public interface IHdtGpr
{
    ValueTask<ulong> ReadGprByNumberAsync(uint number, CancellationToken ct = default);

    ValueTask WriteGprByNumberAsync(uint number, ulong value, CancellationToken ct = default);
}
