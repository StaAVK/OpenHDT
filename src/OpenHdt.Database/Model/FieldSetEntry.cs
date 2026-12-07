namespace OpenHdt.Database.Model;

/// <summary>
/// The fields of one or more registers: a set may be shared, so registers point at it rather than own their
/// fields. Identity is the instance.
/// </summary>
public sealed class FieldSetEntry
{
    private readonly List<FieldEntry> _fields = [];

    public FieldSetEntry(IReadOnlyList<FieldEntry> fields)
    {
        _fields.AddRange(fields);
    }

    // for EF Core when it materializes a row
    private FieldSetEntry()
    {
    }

    public IReadOnlyList<FieldEntry> Fields => _fields;
}
