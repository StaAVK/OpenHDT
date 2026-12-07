namespace OpenHdt.Python.CacheArrays;

/// <summary>A bit field, bits <see cref="Lo"/> to <see cref="Hi"/> inclusive.</summary>
public sealed record ScriptField(string Name, int Lo, int Hi, string Access, string? Description);
