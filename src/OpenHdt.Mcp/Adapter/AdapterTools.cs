using System.ComponentModel;
using ModelContextProtocol.Server;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Mcp.Run;
using OpenHdt.Session.Run;

namespace OpenHdt.Mcp.Adapter;

/// <summary>The adapter between the server and Python scripts, and what the CPU is.</summary>
[McpServerToolType]
internal sealed class AdapterTools(SessionHost host)
{
    [McpServerTool(Name = "acquire_adapter")]
    [Description("Take the adapter now, waiting up to 30 s while another OpenHDT process (a Python script) holds it, so " +
        "the next tool does not wait. Any tool takes it by itself.")]
    public Task<string> AcquireAsync(CancellationToken ct) => host.RunAsync(async (session, c) =>
    {
        await session.AcquireAsync(c);

        return "adapter held";
    }, ct);

    [McpServerTool(Name = "release_adapter")]
    [Description("Close the adapter so that another process (a Python script) can take it. The CPU stays as it is, " +
        "halted or running; the next tool takes the adapter again.")]
    public Task<string> ReleaseAsync(CancellationToken ct) => host.ReleaseAsync(ct);

    [McpServerTool(Name = "cpu_info")]
    [Description("The CPU: IDCODE, name in the register database, generation, run state and, when halted, the " +
        "number of cores and the operating mode of core 0; whether the adapter is held.")]
    public Task<string> CpuInfoAsync(CancellationToken ct) => host.RunAsync(async (session, c) =>
    {
        var state = await session.Run.ReadStateAsync(c);
        var lines = new List<string>
        {
            $"IDCODE {session.Idcode:X8}  {host.CpuName(session.Idcode) ?? "not in the database"}  generation {session.GenerationName}",
            $"state: {RunText.State(state)}",
        };

        if (state == RunState.Halted)
        {
            lines.Add($"cores: {await session.ReadCoreCountAsync(c)}");
            lines.Add($"mode: {RunText.Mode(await session.Mode.ReadAsync(ct: c))}");
        }

        lines.Add($"adapter: {(session.IsHeld ? "held" : "released")}");

        return string.Join('\n', lines);
    }, ct);
}
