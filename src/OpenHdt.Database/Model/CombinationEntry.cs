namespace OpenHdt.Database.Model;

/// <summary>
/// A wide register made of parts, in the order of the source: XMM, or the address and data
/// registers of cache arrays. One part is allowed. Identity is the instance.
/// </summary>
public sealed class CombinationEntry
{
    private readonly List<CombinationPart> _partLinks = [];

    private IReadOnlyList<RegisterEntry>? _parts;

    public CombinationEntry(
        string name,
        int bits,
        RegisterAccess access,
        string? description,
        FieldSetEntry? fieldSet,
        IReadOnlyList<RegisterEntry> parts)
    {
        Name = name;
        Bits = bits;
        Access = access;
        Description = description;
        FieldSet = fieldSet;
        _partLinks.AddRange(parts.Select((part, position) => new CombinationPart(position, part)));
    }

    // for EF Core when it materializes a row
    private CombinationEntry()
    {
    }

    public string Name { get; private set; } = "";

    public int Bits { get; private set; }

    public RegisterAccess Access { get; private set; }

    public string? Description { get; private set; }

    public FieldSetEntry? FieldSet { get; private set; }

    // built on first use: EF Core fills the links after the constructor
    public IReadOnlyList<RegisterEntry> Parts => _parts ??= [.. _partLinks.OrderBy(p => p.Position).Select(p => p.Register)];

    internal IReadOnlyList<CombinationPart> PartLinks => _partLinks;
}
