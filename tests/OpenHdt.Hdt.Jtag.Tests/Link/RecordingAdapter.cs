using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Hdt.Jtag.Tests.Link;

/// <summary>An adapter that passes everything on and remembers each executed queue as text: one transfer per entry.</summary>
internal sealed class RecordingAdapter(IJtagAdapter inner) : IJtagAdapter
{
    /// <summary>Per transfer: "IR 10 C6 00", "DR 76 00 …", "IDLE 4", "SET DBREQ# 1", "READ DBRDY".</summary>
    public List<List<string>> Transfers { get; } = [];

    public bool IsOpen => inner.IsOpen;

    public IReadOnlySet<LineId> Lines => inner.Lines;

    public int ClockHz => inner.ClockHz;

    public ValueTask OpenAsync(CancellationToken ct = default) => inner.OpenAsync(ct);

    public ValueTask CloseAsync(CancellationToken ct = default) => inner.CloseAsync(ct);

    public ValueTask<int> SetClockAsync(int hz, CancellationToken ct = default) => inner.SetClockAsync(hz, ct);

    public ValueTask ExecuteAsync(JtagQueue queue, CancellationToken ct = default)
    {
        Transfers.Add([.. queue.Commands.Select(Describe)]);

        return inner.ExecuteAsync(queue, ct);
    }

    public ValueTask DisposeAsync() => inner.DisposeAsync();

    private static string Describe(JtagCommand command) => command switch
    {
        ScanCommand scan => $"{scan.Register.ToString().ToUpperInvariant()} {scan.Bits} {string.Join(" ", scan.Tdi.AsBytes().ToArray().Select(b => b.ToString("X2")))}",
        IdleCommand idle => $"IDLE {idle.Clocks}",
        SetLineCommand set => $"SET {set.Line} {(set.Asserted ? 1 : 0)}",
        ReadLineCommand read => $"READ {read.Line}",
        _ => command.GetType().Name,
    };
}
