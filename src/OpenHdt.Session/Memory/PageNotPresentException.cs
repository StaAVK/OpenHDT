namespace OpenHdt.Session.Memory;

/// <summary>The walk met an entry with P clear: <see cref="Level"/> is PML4E, PDPTE, PDE or PTE.</summary>
public sealed class PageNotPresentException(ulong linear, string level)
    : Exception($"{level} of linear address {(linear > uint.MaxValue ? linear.ToString("X16") : linear.ToString("X8"))} is not present")
{
    public ulong Linear { get; } = linear;

    public string Level { get; } = level;
}
