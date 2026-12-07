using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Memory;
using OpenHdt.Session.Run;

namespace OpenHdt.Python.Values;

/// <summary>Enumerations of the session as the words of MCP, ignoring case.</summary>
internal static class Words
{
    public static string State(RunState state) => state switch
    {
        RunState.Running => "running",
        RunState.Halted => "halted",
        _ => "left_hdt",
    };

    public static HdtResetKind Reset(string kind) => Parse(kind, nameof(kind), ("hardware", HdtResetKind.ResumeReset), ("init", HdtResetKind.ResumeInit));

    /// <summary>Null when neither is given: the access goes by the memory map. One without the other is refused.</summary>
    public static HdtPhysType? PhysType(string? dest, string? cache)
    {
        if (dest is null && cache is null)
            return null;

        if (dest is null || cache is null)
            throw new ArgumentException("dest and cache go together: both for a PHYS_TYPE of your own, neither for the memory map",
                dest is null ? nameof(dest) : nameof(cache));

        return new HdtPhysType(
            Parse(dest, nameof(dest), ("dram", HdtMemoryDestination.Dram), ("io", HdtMemoryDestination.Io)),
            Parse(cache, nameof(cache), ("uc", HdtCacheMode.Uc), ("wc", HdtCacheMode.Wc), ("cd", HdtCacheMode.Cd), ("wt", HdtCacheMode.Wt),
                ("wp", HdtCacheMode.Wp), ("wb", HdtCacheMode.Wb), ("uc-", HdtCacheMode.UcMinus)));
    }

    public static BreakpointKind Breakpoint(string kind) => Parse(kind, nameof(kind),
        ("execute", BreakpointKind.Execute), ("write", BreakpointKind.Write), ("access", BreakpointKind.Access), ("io", BreakpointKind.Io),
        ("software", BreakpointKind.Software));

    public static string Of(BreakpointKind kind) => kind.ToString().ToLowerInvariant();

    private static T Parse<T>(string text, string name, params (string Word, T Value)[] choices)
    {
        foreach (var (word, value) in choices)
        {
            if (string.Equals(word, text?.Trim(), StringComparison.OrdinalIgnoreCase))
                return value;
        }

        throw new ArgumentException($"{name}: '{text}' is not one of {string.Join(", ", choices.Select(c => c.Word))}", name);
    }
}
