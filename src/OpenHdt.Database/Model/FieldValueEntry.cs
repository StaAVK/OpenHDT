namespace OpenHdt.Database.Model;

/// <summary>A named value of a field, like <c>6:WB</c> of a memory type.</summary>
public sealed class FieldValueEntry
{
    public FieldValueEntry(ulong value, string name)
    {
        Value = value;
        Name = name;
    }

    // for EF Core when it materializes a row
    private FieldValueEntry()
    {
    }

    public ulong Value { get; private set; }

    public string Name { get; private set; } = "";
}
