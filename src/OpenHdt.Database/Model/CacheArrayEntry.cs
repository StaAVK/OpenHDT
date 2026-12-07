namespace OpenHdt.Database.Model;

/// <summary>
/// A cache array reached through an address and a data register, both combination registers.
/// <see cref="ArrayId"/> goes to the <c>ArrayID</c> field of the address register.
/// </summary>
public sealed class CacheArrayEntry
{
    /// <param name="indexes">
    /// How many values the field Index takes; null where 2 to its width says it. HDT 9 knows the 40 entries of the K8 L1
    /// TLBs from its code, not from the field of 64.
    /// </param>
    public CacheArrayEntry(string name, int arrayId, CombinationEntry address, CombinationEntry data, int? indexes = null)
    {
        Name = name;
        ArrayId = arrayId;
        Address = address;
        Data = data;
        Indexes = indexes;
    }

    // for EF Core when it materializes a row
    private CacheArrayEntry()
    {
    }

    public string Name { get; private set; } = "";

    public int ArrayId { get; private set; }

    public CombinationEntry Address { get; private set; } = null!;

    public CombinationEntry Data { get; private set; } = null!;

    public int? Indexes { get; private set; }
}
