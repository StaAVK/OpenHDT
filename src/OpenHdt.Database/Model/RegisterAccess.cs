namespace OpenHdt.Database.Model;

/// <summary>What a register or a field allows. Stored by name.</summary>
public enum RegisterAccess
{
    ReadWrite,
    ReadOnly,
    WriteOnly,
}
