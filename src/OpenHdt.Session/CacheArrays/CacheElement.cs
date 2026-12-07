namespace OpenHdt.Session.CacheArrays;

/// <summary>An element of a cache array: way, index (set) and bank, 0 where the array has no such field.</summary>
public readonly record struct CacheElement(int Way, int Index, int Bank)
{
    public override string ToString() => $"way {Way} index {Index} bank {Bank}";
}
