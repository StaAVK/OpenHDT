namespace OpenHdt.Session.Memory.Map;

/// <summary>The groups of MSRs an address needs beyond the general ones.</summary>
[Flags]
internal enum MapGroups
{
    None = 0,
    Fixed = 1,
    Upper = 2,
}
