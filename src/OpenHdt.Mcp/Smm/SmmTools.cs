using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OpenHdt.Hdt.Frames;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Mcp.Values;

namespace OpenHdt.Mcp.Smm;

/// <summary>SMM by HDT SMI and RSM as tools.</summary>
[McpServerToolType]
internal sealed class SmmTools(SessionHost host)
{
    [McpServerTool(Name = "enter_smm")]
    [Description("Put the halted CPU into SMM (HDT SMI) and halt it at once, before the SMI handler goes far. Pair it " +
        "with leave_smm; an error if the CPU did not end up in SMM.")]
    public Task<string> EnterAsync([Description("core number, 0 when omitted; every core with all_cores")] int? core = null,
        [Description("SMI to every core")] bool all_cores = false, CancellationToken ct = default) => host.RunAsync(async (session, c) =>
    {
        await session.Smm.EnterAsync(Cores(core, all_cores), c);

        return "in SMM";
    }, ct);

    [McpServerTool(Name = "leave_smm")]
    [Description("Leave SMM entered by enter_smm (HDT RSM): the core goes on from where the SMI came, and every other " +
        "core is let go as by resume, so the CPU runs afterwards (wait_stopped, halt). Refused when a core named does " +
        "not report SMM (DebugStatus): RSM outside SMM brings the board down.")]
    public Task<string> LeaveAsync([Description("core number, 0 when omitted; every core with all_cores")] int? core = null,
        [Description("RSM to every core, one by one")] bool all_cores = false, CancellationToken ct = default) => host.RunAsync(async (session, c) =>
    {
        await session.Smm.LeaveAsync(Cores(core, all_cores), c);

        return "left SMM";
    }, ct);

    private static CoreSelection? Cores(int? core, bool all)
    {
        if (all && core is not null)
            throw new McpException("give core or all_cores, not both");

        return all ? CoreSelection.All : CoreArgument.Parse(core);
    }
}
