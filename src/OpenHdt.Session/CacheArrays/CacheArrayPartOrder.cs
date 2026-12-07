namespace OpenHdt.Session.CacheArrays;

/// <summary>
/// The order the data parts of a cache array go to and from the CPU. The value is put together by the place of a part
/// in the database, the first one high, whatever the order.
/// </summary>
internal enum CacheArrayPartOrder
{
    /// <summary>The first part of the database first: K7, as checked on the board (2026-10-29) [H].</summary>
    HighFirst,

    /// <summary>The last part of the database first: K8, as HDT 9 reads and writes them [S].</summary>
    LowFirst,
}
