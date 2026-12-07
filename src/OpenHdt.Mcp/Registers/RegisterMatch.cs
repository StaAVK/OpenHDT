using OpenHdt.Database.Model;

namespace OpenHdt.Mcp.Registers;

/// <summary>A register found by <see cref="RegisterNames.Search"/>.</summary>
/// <param name="Fields">
/// The fields whose name and description hold every word, in the order of the set; at any rank, so it may be empty when
/// the register matched by its own text.
/// </param>
internal sealed record RegisterMatch(RegisterEntry Register, RegisterMatchRank Rank, IReadOnlyList<FieldEntry> Fields);
