using ModelContextProtocol;
using OpenHdt.Hdt.Frames;

namespace OpenHdt.Mcp.Values;

/// <summary>The argument <c>core</c> of a tool: a core number, none being core 0 (or every core, for breakpoints).</summary>
internal static class CoreArgument
{
    public const string Help = "core number, 0 when omitted; cpu_info gives how many there are";

    public const string BreakpointHelp = "core number; every core when omitted";

    public static CoreSelection? Parse(int? core) => core switch
    {
        null => null,
        < 0 or > CoreSelection.MaxCore => throw new McpException($"core: {core} is out of 0..{CoreSelection.MaxCore}"),
        _ => CoreSelection.Single(core.Value),
    };
}
