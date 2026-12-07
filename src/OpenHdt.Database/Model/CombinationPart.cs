namespace OpenHdt.Database.Model;

/// <summary>A part of a combination register at its place: collections of EF Core keep no order, the position does.</summary>
internal sealed class CombinationPart
{
    public CombinationPart(int position, RegisterEntry register)
    {
        Position = position;
        Register = register;
    }

    // for EF Core when it materializes a row
    private CombinationPart()
    {
    }

    public int Position { get; private set; }

    public RegisterEntry Register { get; private set; } = null!;
}
