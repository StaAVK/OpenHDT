using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;

namespace OpenHdt.Session.CacheArrays;

/// <summary>
/// The diagnostic cache arrays of the halted CPU: L1 data and instruction caches, L2, their TLBs, predecode and
/// branch arrays, through an address (select) and a data register, no bus cycle. Nothing written is refused: a wrong
/// tag or state can bring the CPU down. The caches are not flushed. Each core has its own arrays; <c>cores</c>: null is
/// core 0, a read goes to one core, a write to one or to all.
/// </summary>
public interface ICacheArrayService
{
    /// <summary>
    /// The arrays of the set, in the order of the database; touches no CPU. The indexes of the L2 arrays of K8 follow the
    /// size of L2 once an element of one of them was read or written.
    /// </summary>
    IReadOnlyList<CacheArray> List();

    /// <summary>By the whole name, case-insensitive.</summary>
    /// <exception cref="KeyNotFoundException">No array of this name.</exception>
    CacheArray Find(string name);

    /// <summary>
    /// The select with W = 0, then the parts of the data register in the order of the generation: high first on K7, low
    /// first on K8. The first part of the database is the high one either way.
    /// </summary>
    /// <returns><see cref="CacheArray.DataBits"/> bits; the caller takes the fields apart by <see cref="CacheArray.DataFields"/>.</returns>
    ValueTask<BitString> ReadAsync(string array, CacheElement element, CoreSelection? cores = null, CancellationToken ct = default);

    /// <summary>
    /// The parts of the data register in the order of the generation, then the select with W = 1, as HDT 7 and HDT 9 do.
    /// The CPU computes the parity or ECC of what it takes, unless <paramref name="keepCheckBits"/> sets SP and SE,
    /// whichever the array has. Not read back.
    /// </summary>
    /// <param name="value"><see cref="CacheArray.DataBits"/> bits.</param>
    ValueTask WriteAsync(string array, CacheElement element, BitString value, bool keepCheckBits = false, CoreSelection? cores = null,
        CancellationToken ct = default);
}
