using OpenHdt.Hdt.Operations;

namespace OpenHdt.Session.CacheArrays;

/// <summary>
/// The L2 of the CPU as it reports it: the arrays whose number of indexes follows its size, and how big it is. The field
/// Index of their select may address more sets than the L2 of this CPU has; the upper ones then repeat the lower.
/// </summary>
internal interface IL2CacheSizeReader
{
    /// <summary>Cache arrays of the set, by name, whose number of indexes follows the size of L2.</summary>
    IReadOnlyList<string> Arrays { get; }

    /// <summary>The size of L2 in KiB, read from the halted CPU.</summary>
    ValueTask<int> ReadKiBAsync(IHdtCpu cpu, CancellationToken ct);
}
