namespace OpenHdt.Mcp.Registers;

/// <summary>Where the words of a query were found; the first that fits, better ranks first.</summary>
internal enum RegisterMatchRank
{
    /// <summary>The name equals the words joined by one space.</summary>
    ExactName,

    /// <summary>Every word is in the name, and the name starts with the first one.</summary>
    NamePrefix,

    /// <summary>Every word is in the name.</summary>
    Name,

    /// <summary>Every word is in the name or the description of the register.</summary>
    Description,

    /// <summary>Only a field holds every word in its name or description.</summary>
    Field,
}
