namespace OpenHdt.Database.Model;

/// <summary>
/// A register written to several places: read from <see cref="Read"/>, written to every register of
/// <see cref="Writes"/> in order, then <c>MISC</c> <see cref="Misc"/> when it is not null. Without it hardware
/// breakpoints do not arm: DR0-DR3 go to three SRBs and then MISC 7.
/// </summary>
public sealed class CompoundEntry
{
    private readonly List<CompoundWrite> _writeLinks = [];

    private IReadOnlyList<RegisterEntry>? _writes;

    public CompoundEntry(
        string name,
        int bits,
        RegisterAccess access,
        string? description,
        FieldSetEntry? fieldSet,
        RegisterEntry read,
        IReadOnlyList<RegisterEntry> writes,
        int? misc)
    {
        Name = name;
        Bits = bits;
        Access = access;
        Description = description;
        FieldSet = fieldSet;
        Read = read;
        Misc = misc;
        _writeLinks.AddRange(writes.Select((write, position) => new CompoundWrite(position, write)));
    }

    // for EF Core when it materializes a row
    private CompoundEntry()
    {
    }

    public string Name { get; private set; } = "";

    public int Bits { get; private set; }

    public RegisterAccess Access { get; private set; }

    public string? Description { get; private set; }

    public FieldSetEntry? FieldSet { get; private set; }

    public RegisterEntry Read { get; private set; } = null!;

    // built on first use: EF Core fills the links after the constructor
    public IReadOnlyList<RegisterEntry> Writes => _writes ??= [.. _writeLinks.OrderBy(w => w.Position).Select(w => w.Register)];

    public int? Misc { get; private set; }

    internal IReadOnlyList<CompoundWrite> WriteLinks => _writeLinks;
}
