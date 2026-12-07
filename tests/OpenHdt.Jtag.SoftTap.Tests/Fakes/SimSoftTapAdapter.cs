using OpenHdt.Bits;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.SoftTap.Adapter;
using OpenHdt.Jtag.SoftTap.Primitives;
using OpenHdt.Jtag.SoftTap.Tap;
using OpenHdt.Jtag.Testing.Chain;

namespace OpenHdt.Jtag.SoftTap.Tests.Fakes;

/// <summary>
/// A <see cref="SoftTapAdapter"/> over <see cref="TapChainModel"/> that follows the rule of real adapters: primitives are
/// only recorded, the model is clocked in <see cref="FlushAsync"/>.
/// </summary>
internal sealed class SimSoftTapAdapter : SoftTapAdapter
{
    private readonly SimPrimitives _sim;
    private readonly List<Action> _pending = [];
    private readonly HashSet<LineId> _lines;
    private bool _open;

    public SimSoftTapAdapter(TapChainModel chain, IEnumerable<LineId>? lines = null, ITapController? tap = null)
        : base(tap)
    {
        Chain = chain;
        _sim = new SimPrimitives(chain);
        _lines = [.. lines ?? []];
    }

    public TapChainModel Chain { get; }

    /// <summary>Current logical level of every line (outputs as driven, inputs as set by the test).</summary>
    public Dictionary<LineId, bool> Levels { get; } = [];

    public int Flushes { get; private set; }

    public int Pending => _pending.Count;

    public override bool IsOpen => _open;

    public override IReadOnlySet<LineId> Lines => _lines;

    public override int ClockHz => 0;

    public override ValueTask OpenAsync(CancellationToken ct = default)
    {
        _open = true;
        return ValueTask.CompletedTask;
    }

    public override ValueTask CloseAsync(CancellationToken ct = default)
    {
        _open = false;
        return ValueTask.CompletedTask;
    }

    public override ValueTask<int> SetClockAsync(int hz, CancellationToken ct = default) => ValueTask.FromResult(hz);

    protected override ValueTask FlushAsync(CancellationToken ct)
    {
        foreach (var action in _pending) action();
        _pending.Clear();
        Flushes++;
        return ValueTask.CompletedTask;
    }

    protected override void DiscardPending() => _pending.Clear();

    protected override void ClockTms(uint tms, int clocks, bool tdi, BitTarget? tdo) =>
        _pending.Add(() => _sim.ClockTms(tms, clocks, tdi, tdo));

    // the string is immutable, so the deferred action can keep it as is
    protected override void ShiftBits(BitString tdi, BitTarget? tdo) => _pending.Add(() => _sim.ShiftBits(tdi, tdo));

    protected override void Idle(int clocks) => _pending.Add(() => _sim.Idle(clocks));

    protected override void SetLine(LineId line, bool asserted) => _pending.Add(() => Levels[line] = asserted);

    protected override void ReadLine(ReadLineCommand target) =>
        _pending.Add(() => target.SetLevel(Levels.GetValueOrDefault(target.Line)));
}
