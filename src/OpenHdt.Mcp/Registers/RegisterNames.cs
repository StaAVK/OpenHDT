using OpenHdt.Database.Model;

namespace OpenHdt.Mcp.Registers;

/// <summary>
/// The register names of MCP over a set: <c>Kind:Name</c> or a bare name, and the search by words. The kinds are the
/// spaces a session reads and writes; APIC and CPUID registers have no way of access yet and are left out.
/// </summary>
internal static class RegisterNames
{
    // the order of the kinds in the search and in the message of a bare name of several kinds
    private static readonly RegisterSpace[] Kinds = [RegisterSpace.Gpr, RegisterSpace.Srb, RegisterSpace.Msr];

    /// <summary>
    /// A register as MCP names it: <c>Kind:Name</c> as <see cref="RegisterEntry.ToString"/> prints it, or a bare name
    /// that one kind has.
    /// </summary>
    /// <exception cref="KeyNotFoundException">No such register.</exception>
    /// <exception cref="ArgumentException">An empty name, or a bare name that several kinds have.</exception>
    public static RegisterEntry Resolve(RegisterSetContent set, string text)
    {
        ArgumentNullException.ThrowIfNull(set);

        var name = text?.Trim() ?? "";
        if (name.Length == 0)
            throw new ArgumentException("a register name is empty");

        // a prefix is a kind only when it is one of the words: names of the database may hold a colon
        int colon = name.IndexOf(':');
        var prefix = colon > 0 ? name[..colon].Trim() : "";
        if (Kinds.Where(k => string.Equals(k.ToString(), prefix, StringComparison.OrdinalIgnoreCase)).ToList() is [var kind])
            return set.FindOrDefault(kind, name[(colon + 1)..].Trim()) ?? throw new KeyNotFoundException(Missing(name));

        var found = Kinds.Select(k => set.FindOrDefault(k, name)).OfType<RegisterEntry>().ToList();

        return found.Count switch
        {
            1 => found[0],
            0 => throw new KeyNotFoundException(Missing(name)),
            _ => throw new ArgumentException($"{name} is in several kinds, name one: {string.Join(", ", found)}"),
        };
    }

    /// <summary>
    /// Every register whose own text, or the text of one of its fields, holds every word of <paramref name="text"/>
    /// ignoring case; ordered by rank, then by kind, then by the database. Nothing is cut off.
    /// </summary>
    /// <exception cref="ArgumentException"><paramref name="text"/> has no words.</exception>
    public static IReadOnlyList<RegisterMatch> Search(RegisterSetContent set, string text)
    {
        ArgumentNullException.ThrowIfNull(set);

        var words = RegisterMatching.Words(text);

        // the kinds in their order, each in the order of the database: the stable sort by rank keeps it
        var all = Kinds.SelectMany(k => set.Registers.Where(r => r.Space == k));

        return [.. all.Select(r => RegisterMatching.Match(r, words)).OfType<RegisterMatch>().OrderBy(m => m.Rank)];
    }

    private static string Missing(string name) => $"no register {name}; look it up with search_registers";
}
