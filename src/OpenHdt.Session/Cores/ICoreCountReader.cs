using OpenHdt.Session.Pci;

namespace OpenHdt.Session.Cores;

/// <summary>How many cores the CPU has, as it reports it; read from a halted CPU.</summary>
internal interface ICoreCountReader
{
    ValueTask<int> ReadAsync(IPciService pci, CancellationToken ct);
}
