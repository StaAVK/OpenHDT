namespace OpenHdt.Hdt.Operations;

/// <summary>MSRs by number, 64 bits each.</summary>
public interface IHdtMsr
{
    ValueTask<ulong> ReadMsrAsync(uint number, CancellationToken ct = default);

    ValueTask WriteMsrAsync(uint number, ulong value, CancellationToken ct = default);
}
