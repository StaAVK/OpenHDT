namespace OpenHdt.Database.Model;

/// <summary>A bit field, bits <see cref="Lo"/> to <see cref="Hi"/> inclusive. Fields of a set may overlap, as in HDT.</summary>
public sealed class FieldEntry
{
    private readonly List<FieldValueEntry> _values = [];

    public FieldEntry(string name, int lo, int hi, RegisterAccess access, string? description, IReadOnlyList<FieldValueEntry> values)
    {
        Name = name;
        Lo = lo;
        Hi = hi;
        Access = access;
        Description = description;
        _values.AddRange(values);
    }

    // for EF Core when it materializes a row
    private FieldEntry()
    {
    }

    public string Name { get; private set; } = "";

    public int Lo { get; private set; }

    public int Hi { get; private set; }

    public RegisterAccess Access { get; private set; }

    public string? Description { get; private set; }

    public IReadOnlyList<FieldValueEntry> Values => _values;
}
