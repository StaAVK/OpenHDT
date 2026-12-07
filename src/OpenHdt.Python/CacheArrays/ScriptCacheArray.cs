namespace OpenHdt.Python.CacheArrays;

/// <summary>A cache array of the database and the fields of its element.</summary>
public sealed record ScriptCacheArray(string Name, int ArrayId, int Ways, int Indexes, int Banks, int DataBits,
    bool CanKeepCheckBits, ScriptField[] DataFields);
