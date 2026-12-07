namespace OpenHdt.Database.Model;

/// <summary>A register a compound writes, at its place: collections of EF Core keep no order, the position does.</summary>
internal sealed class CompoundWrite
{
    public CompoundWrite(int position, RegisterEntry register)
    {
        Position = position;
        Register = register;
    }

    // for EF Core when it materializes a row
    private CompoundWrite()
    {
    }

    public int Position { get; private set; }

    public RegisterEntry Register { get; private set; } = null!;
}
