using System.ComponentModel;
using System.Text;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using OpenHdt.Bits;
using OpenHdt.Mcp.Hosting;
using OpenHdt.Mcp.Values;
using OpenHdt.Session.CacheArrays;

namespace OpenHdt.Mcp.CacheArrays;

/// <summary>The cache arrays by the description of the database as tools.</summary>
[McpServerToolType]
internal sealed class CacheArrayTools(SessionHost host)
{
    private const int MaxElements = 4096;

    [McpServerTool(Name = "cache_array_list")]
    [Description("The diagnostic cache arrays of this CPU (L1 data, L1 instructions, L2, TLB, predecode, branch " +
        "prediction) from the register database: id, ways, indexes, banks, data bits, whether the check bits can be " +
        "kept on write. Needs no halted CPU. On K8 the indexes of L2 follow the size the CPU reports (SYS_INITL), " +
        "read on the first access to an L2 array; until then they are those of the field.")]
    public Task<string> ListAsync(CancellationToken ct) => host.RunAsync((session, _) =>
    {
        var arrays = session.CacheArrays.List();
        if (arrays.Count == 0)
            return ValueTask.FromResult("no cache arrays in the database");

        var text = new StringBuilder();
        foreach (var array in arrays)
        {
            text.Append($"{array.Name}  id {array.ArrayId}  ways {array.Ways}  indexes {array.Indexes}  banks {array.Banks}  " +
                $"data {array.DataBits} bit{(array.CanKeepCheckBits ? "  keep_check_bits" : "")}\n");
        }

        return ValueTask.FromResult(text.ToString());
    }, ct);

    [McpServerTool(Name = "cache_array_read")]
    [Description("Read elements of a cache array of the halted CPU (no bus cycle) and show them by fields. Every way " +
        "and every bank of each index unless way or bank is given; at most 4096 elements.")]
    public Task<string> ReadAsync([Description("array name as cache_array_list prints it")] string array,
        [Description("first index")] int index = 0, [Description("indexes")] int count = 1,
        [Description("one way; all when omitted")] int? way = null,
        [Description("one bank; all when omitted")] int? bank = null, [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        return host.RunAsync(async (session, c) =>
        {
            var description = session.CacheArrays.Find(array);
            var ways = way is { } w ? [w] : Enumerable.Range(0, description.Ways).ToArray();
            var banks = bank is { } b ? [b] : Enumerable.Range(0, description.Banks).ToArray();
            if (count < 1 || (long)count * ways.Length * banks.Length > MaxElements)
                throw new McpException($"count: 1 or more indexes, at most {MaxElements} elements in all");

            var text = new StringBuilder();
            for (int i = index; i < index + count; i++)
            {
                foreach (int wayOf in ways)
                {
                    foreach (int bankOf in banks)
                    {
                        var element = new CacheElement(wayOf, i, bankOf);
                        var value = await session.CacheArrays.ReadAsync(description.Name, element, CoreArgument.Parse(core), c);
                        text.Append($"{element}  {Hex.Format(value)}  {Fields(description, value)}\n");
                    }
                }
            }

            return text.ToString();
        }, ct);
    }

    [McpServerTool(Name = "cache_array_write")]
    [Description("Write ONE element of a cache array of the halted CPU, then read it back; returns both. It changes " +
        "the CPU: a wrong tag, state or parity can bring it down. The CPU computes parity and ECC unless " +
        "keep_check_bits is set: it sets SP and SE, whichever the array has (only arrays with one of them).")]
    public Task<string> WriteAsync([Description("array name as cache_array_list prints it")] string array,
        [Description("way")] int way, [Description("index")] int index, [Description("data, hex string of the whole element")] string value,
        [Description("bank, 0 without banks")] int bank = 0,
        [Description("write the check bits as given")] bool keep_check_bits = false, [Description(CoreArgument.Help)] int? core = null, CancellationToken ct = default)
    {
        var bits = Hex.ParseBits(value);

        return host.RunAsync(async (session, c) =>
        {
            var description = session.CacheArrays.Find(array);
            var element = new CacheElement(way, index, bank);
            var data = Hex.Fit(bits, description.DataBits);
            await session.CacheArrays.WriteAsync(description.Name, element, data, keep_check_bits, CoreArgument.Parse(core), c);
            var back = await session.CacheArrays.ReadAsync(description.Name, element, CoreArgument.Parse(core), c);

            return $"{element}\nwritten    {Hex.Format(data)}\nread back  {Hex.Format(back)}  {Fields(description, back)}";
        }, ct);
    }

    private static string Fields(CacheArray array, BitString value) =>
        string.Join(' ', array.DataFields.Select(f => $"{f.Name}={Hex.Format(value.Slice(f.Lo, f.Hi - f.Lo + 1))}"));
}
