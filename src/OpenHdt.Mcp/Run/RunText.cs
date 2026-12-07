using OpenHdt.Mcp.Breakpoints;
using OpenHdt.Session.Mode;
using OpenHdt.Session.Run;

namespace OpenHdt.Mcp.Run;

/// <summary>How the run state, the mode and a stop read in answers.</summary>
internal static class RunText
{
    public static string State(RunState state) => state switch
    {
        RunState.Halted => "halted",
        RunState.Running => "running",
        _ => "left HDT by itself (board reset, CF9, power); halt takes it again",
    };

    public static string Mode(CpuMode mode)
    {
        var words = new List<string>
        {
            mode.Mode switch
            {
                CpuOperatingMode.Long => mode.Code == CodeWidth.Bits64 ? "long" : "long, compatibility",
                CpuOperatingMode.Protected => "protected",
                _ => "real",
            },
            mode.Code switch
            {
                CodeWidth.Bits64 => "64-bit code",
                CodeWidth.Bits32 => "32-bit code",
                _ => "16-bit code",
            },
        };
        if (mode.Paging)
            words.Add("paging");

        if (mode.Pse)
            words.Add("PSE");

        if (mode.Pae)
            words.Add("PAE");

        if (mode.Smm)
            words.Add("SMM");

        return string.Join(", ", words);
    }

    public static string Stop(StopResult stop)
    {
        var where = stop.Core is { } core ? $"stopped at {stop.At} of core {core}" : $"stopped at {stop.At}";

        return stop.Hit is { } hit ? $"{where} on {BreakpointText.Describe(hit)}" : where;
    }
}
