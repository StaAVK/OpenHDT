namespace OpenHdt.Database.Model;

/// <summary>
/// A physical register. Several entries may share the space and the address: names and widths of one address,
/// as SRB 0x138 is both BU_MCA_CTL (64 bits) and BU_MCA_CTL_LO (32 bits) in HDT 7 [S]. Identity is the instance.
/// </summary>
public sealed class RegisterEntry
{
    public RegisterEntry(
        RegisterSpace space,
        ulong address,
        string name,
        int bits,
        RegisterAccess access,
        string? description,
        FieldSetEntry? fieldSet)
    {
        Space = space;
        Address = address;
        Name = name;
        Bits = bits;
        Access = access;
        Description = description;
        FieldSet = fieldSet;
    }

    // for EF Core when it materializes a row
    private RegisterEntry()
    {
    }

    public RegisterSpace Space { get; private set; }

    public ulong Address { get; private set; }

    public string Name { get; private set; } = "";

    public int Bits { get; private set; }

    public RegisterAccess Access { get; private set; }

    public string? Description { get; private set; }

    public FieldSetEntry? FieldSet { get; private set; }

    /// <summary>The field by name, case aside.</summary>
    /// <exception cref="KeyNotFoundException">The register has no such field.</exception>
    public FieldEntry Field(string name)
    {
        ArgumentNullException.ThrowIfNull(name);

        return FieldSet?.Fields.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.OrdinalIgnoreCase))
            ?? throw new KeyNotFoundException($"{this} has no field {name}");
    }

    /// <summary>The space and the name, for messages: <c>Msr:SYS_CFG</c>.</summary>
    public override string ToString() => $"{Space}:{Name}";
}
