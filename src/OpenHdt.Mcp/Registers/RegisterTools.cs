using System.ComponentModel;
using System.Text;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Mcp.Values;
using OpenHdt.Bits;
using OpenHdt.Database.Model;
using OpenHdt.Hdt.Frames;
using OpenHdt.Session;

namespace OpenHdt.Mcp.Registers;

/// <summary>Registers by the names of the database and their search as tools.</summary>
[McpServerToolType]
internal sealed class RegisterTools(SessionHost host)
{
    private const int MaxNames = 64;
    private const int MaxLimit = 200;

    [McpServerTool(Name = "read_registers")]
    [Description("Read registers of a halted CPU by name: Kind:Name as search_registers prints it (\"Msr:SYS_CFG\"), " +
        "or a bare name that only one kind has (\"rAX\").")]
    public Task<string> ReadAsync([Description("register names, e.g. [\"rIP\", \"Msr:SYS_CFG\"]")] string[] names,
        [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        if (names is not { Length: > 0 and <= MaxNames })
            throw new McpException($"names: 1..{MaxNames} register names");

        var cores = CoreArgument.Parse(core);

        return host.RunAsync(async (session, c) =>
        {
            var text = new StringBuilder();
            foreach (var name in names)
            {
                var register = RegisterNames.Resolve(host.Set(session), name);
                var value = await ReadAsync(session, register, cores, c);
                text.Append($"{register} = {Hex.Format(value)}\n");
            }

            return text.ToString();
        }, ct);
    }

    [McpServerTool(Name = "write_register")]
    [Description("Write one register of a halted CPU by name (as read_registers). The value is hex; it may be shorter " +
        "than the register, not wider. all_copies writes every copy of an SRB that search_registers lists, then the " +
        "MISC of the database (the debug registers and CR4 need it); other registers are written alone.")]
    public Task<string> WriteAsync([Description("register name")] string name, [Description("value, hex string")] string value,
        [Description("write every copy of an SRB")] bool all_copies = false, [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        var bits = Hex.ParseBits(value);
        var cores = CoreArgument.Parse(core);

        return host.RunAsync(async (session, c) =>
        {
            var register = RegisterNames.Resolve(host.Set(session), name);
            var fitted = Hex.Fit(bits, register.Bits);
            await WriteAsync(session, register, fitted, all_copies, cores, c);

            return $"{register} = {Hex.Format(fitted)}";
        }, ct);
    }

    [McpServerTool(Name = "search_registers")]
    [Description("Search the register database of this CPU by words of names and descriptions of registers and their " +
        "fields; every word must be found. Best matches first: the exact name, then names, descriptions, fields. " +
        "Needs no halted CPU.")]
    public Task<string> SearchAsync([Description("words to look for")] string text,
        [Description("maximum results, 1..200")] int limit = 40, CancellationToken ct = default)
    {
        if (limit is < 1 or > MaxLimit)
            throw new McpException($"limit: {limit} is out of 1..{MaxLimit}");

        return host.RunAsync((session, _) =>
        {
            var found = RegisterNames.Search(host.Set(session), text);
            if (found.Count == 0)
                return ValueTask.FromResult("nothing found");

            var answer = new StringBuilder();
            foreach (var match in found.Take(limit))
            {
                var register = match.Register;
                answer.Append($"{register}  {register.Bits} bit");
                if (!string.IsNullOrEmpty(register.Description) && register.Description != register.Name)
                    answer.Append("  - ").Append(register.Description);

                answer.Append('\n');
                foreach (var field in match.Fields)
                    answer.Append($"    {field.Name}[{field.Hi}:{field.Lo}]  - {field.Description}\n");
            }

            if (found.Count > limit)
                answer.Append($"... {found.Count - limit} more\n");

            return ValueTask.FromResult(answer.ToString());
        }, ct);
    }

    // Resolve gives only these three spaces
    private static ValueTask<BitString> ReadAsync(IHdtSession session, RegisterEntry register, CoreSelection? cores, CancellationToken ct) =>
        register.Space switch
        {
            RegisterSpace.Gpr => session.Registers.ReadGprAsync(register.Name, cores, ct),
            RegisterSpace.Srb => session.Registers.ReadSrbAsync(register.Name, cores, ct),
            _ => session.Registers.ReadMsrAsync(register.Name, cores, ct),
        };

    // only an SRB has copies
    private static ValueTask WriteAsync(IHdtSession session, RegisterEntry register, BitString value, bool allCopies,
        CoreSelection? cores, CancellationToken ct) => register.Space switch
    {
        RegisterSpace.Gpr => session.Registers.WriteGprAsync(register.Name, value, cores, ct),
        RegisterSpace.Srb => session.Registers.WriteSrbAsync(register.Name, value, allCopies, cores, ct),
        _ => session.Registers.WriteMsrAsync(register.Name, value, cores, ct),
    };
}
