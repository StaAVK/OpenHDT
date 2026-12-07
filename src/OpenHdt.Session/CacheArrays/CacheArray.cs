using OpenHdt.Database.Model;

namespace OpenHdt.Session.CacheArrays;

/// <summary>
/// A cache array as the register database describes it. The counts are 2 to the width of the fields WAY,
/// Index and Bank of the address register, 1 where it has none; the database may give the number of indexes itself
/// (40 entries of the L1 TLBs of K8, whose field addresses 64). The L2 arrays of K8 take it from the size of L2 the CPU
/// reports, after the first access to one of them; until then from the field.
/// </summary>
/// <param name="ArrayId">What goes to the field ArrayID; several arrays share one (the tags of L1D, L1I and L2 are 0).</param>
/// <param name="DataBits">Width of the data register: the value read and written.</param>
/// <param name="AddressFields">Fields of the address (select) register.</param>
/// <param name="DataFields">Fields of an element, over <paramref name="DataBits"/>.</param>
/// <param name="CanKeepCheckBits">The address register has SP or SE, or both: a write can keep its own parity or ECC.</param>
public sealed record CacheArray(
    string Name,
    int ArrayId,
    int Ways,
    int Indexes,
    int Banks,
    int DataBits,
    IReadOnlyList<FieldEntry> AddressFields,
    IReadOnlyList<FieldEntry> DataFields,
    bool CanKeepCheckBits)
{
    public override string ToString() => Name;
}
