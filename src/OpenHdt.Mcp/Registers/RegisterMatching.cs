using OpenHdt.Database.Model;

namespace OpenHdt.Mcp.Registers;

/// <summary>The search rules for one register: which rank it gets for the words, and which fields hold them.</summary>
internal static class RegisterMatching
{
    private const StringComparison Comparison = StringComparison.OrdinalIgnoreCase;

    /// <summary>The words of a query, split at white space.</summary>
    /// <exception cref="ArgumentException">There are none.</exception>
    public static string[] Words(string text)
    {
        ArgumentNullException.ThrowIfNull(text);

        var words = text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
            throw new ArgumentException("the query has no words", nameof(text));

        return words;
    }

    /// <summary>The match of the register, or null when neither its text nor any field holds every word.</summary>
    public static RegisterMatch? Match(RegisterEntry register, string[] words)
    {
        IReadOnlyList<FieldEntry> fields = [.. (register.FieldSet?.Fields ?? []).Where(f => HoldsAll(words, f.Name, f.Description))];

        return RankOf(register, words, fields.Count > 0) is { } rank ? new RegisterMatch(register, rank, fields) : null;
    }

    private static RegisterMatchRank? RankOf(RegisterEntry register, string[] words, bool byField)
    {
        if (string.Equals(register.Name, string.Join(' ', words), Comparison))
            return RegisterMatchRank.ExactName;

        if (HoldsAll(words, register.Name, null))
            return register.Name.StartsWith(words[0], Comparison) ? RegisterMatchRank.NamePrefix : RegisterMatchRank.Name;

        if (HoldsAll(words, register.Name, register.Description))
            return RegisterMatchRank.Description;

        return byField ? RegisterMatchRank.Field : null;
    }

    // a word may sit in the name and another in the description of the same thing, never across a register and a field
    private static bool HoldsAll(string[] words, string name, string? description) =>
        words.All(w => name.Contains(w, Comparison) || (description?.Contains(w, Comparison) ?? false));
}
