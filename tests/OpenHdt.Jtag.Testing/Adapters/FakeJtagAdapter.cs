using OpenHdt.Bits;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.Tap;
using OpenHdt.Jtag.Testing.Chain;

namespace OpenHdt.Jtag.Testing.Adapters;

/// <summary>
/// An adapter with a built-in TAP, over <see cref="TapChainModel"/>: it runs scan-level commands itself and uses nothing
/// from SoftTap, so the contract tests see a second, independent kind of adapter. Also a stand-in for hardware for the
/// layers above.
/// </summary>
public sealed class FakeJtagAdapter : IJtagAdapter
{
    private readonly HashSet<LineId> _lines;
    private TapState? _state;

    public FakeJtagAdapter(TapChainModel chain, IEnumerable<LineId> lines)
    {
        Chain = chain;
        _lines = [.. lines];
    }

    public TapChainModel Chain { get; }

    /// <summary>Logical level of every line: outputs as driven, inputs as the test sets them.</summary>
    public Dictionary<LineId, bool> Levels { get; } = [];

    /// <summary>
    /// The level of an input line from a model of the target; <c>null</c> falls back to <see cref="Levels"/>. Every read
    /// of a line calls it, so a model can count reads as time.
    /// </summary>
    public Func<LineId, bool?>? InputLevel { get; set; }

    /// <summary>Called when an output line changes its logical level, including the release on close.</summary>
    public Action<LineId, bool>? OutputChanged { get; set; }

    /// <summary>Outputs in the order they were released when the adapter closed.</summary>
    public List<LineId> ReleaseLog { get; } = [];

    public bool IsOpen { get; private set; }

    public IReadOnlySet<LineId> Lines => _lines;

    public int ClockHz { get; private set; }

    public ValueTask OpenAsync(CancellationToken ct = default)
    {
        IsOpen = true;
        _state = null;
        return ValueTask.CompletedTask;
    }

    public ValueTask CloseAsync(CancellationToken ct = default)
    {
        if (!IsOpen) return ValueTask.CompletedTask;
        foreach (var line in _lines.Where(l => l.Direction == LineDirection.Output).OrderBy(l => l.ReleaseOrder))
        {
            Drive(line, false);
            ReleaseLog.Add(line);
        }
        IsOpen = false;
        return ValueTask.CompletedTask;
    }

    public ValueTask<int> SetClockAsync(int hz, CancellationToken ct = default)
    {
        ClockHz = hz;
        return ValueTask.FromResult(hz);
    }

    public ValueTask ExecuteAsync(JtagQueue queue, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(queue);
        if (queue.IsExecuted) throw new InvalidOperationException("the queue has already been executed");
        if (!IsOpen) throw new JtagAdapterException(JtagAdapterError.NotOpen, "the adapter is not open");
        try
        {
            foreach (var command in queue.Commands)
            {
                ct.ThrowIfCancellationRequested();
                Run(command);
            }
            queue.MarkExecuted();
        }
        catch
        {
            _state = null;
            throw;
        }
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => CloseAsync();

    private void Run(JtagCommand command)
    {
        switch (command)
        {
            case ResetTapCommand:
                for (int i = 0; i < 5; i++) Chain.Clock(true, false);
                _state = TapState.TestLogicReset;
                break;
            case MoveCommand move:
                MoveTo(move.Target);
                break;
            case IdleCommand idle:
                if (State() is not (TapState.RunTestIdle or TapState.PauseDr or TapState.PauseIr))
                    throw new InvalidOperationException($"idle clocks are not allowed in {_state}");
                for (int i = 0; i < idle.Clocks; i++) Chain.Clock(false, false);
                break;
            case ScanCommand scan:
                Scan(scan);
                break;
            case SetLineCommand set:
                RequireLine(set.Line);
                Drive(set.Line, set.Asserted);
                break;
            case ReadLineCommand read:
                RequireLine(read.Line);
                read.SetLevel(InputLevel?.Invoke(read.Line) ?? Levels.GetValueOrDefault(read.Line));
                break;
            default:
                throw new NotSupportedException(command.GetType().Name);
        }
    }

    private void Scan(ScanCommand scan)
    {
        var shift = scan.Register == ScanRegister.Ir ? TapState.ShiftIr : TapState.ShiftDr;
        MoveTo(shift);
        var tdi = scan.Tdi;
        bool stay = scan.EndState == shift;
        for (int i = 0; i < scan.Bits; i++)
        {
            bool last = i == scan.Bits - 1;
            bool tdo = Chain.Clock(last && !stay, tdi[i]);
            if (scan.TdoBuffer is { } buffer)
                buffer[i] = tdo;
        }

        _state = Chain.State;
        MoveTo(scan.EndState);
    }

    // walks the model's own transition table breadth-first: no code shared with the library's TapGraph
    private void MoveTo(TapState target)
    {
        var from = State();
        if (from == target) return;
        var previous = new Dictionary<TapState, (TapState From, bool Tms)>();
        var queue = new Queue<TapState>([from]);
        while (queue.Count > 0 && !previous.ContainsKey(target))
        {
            var s = queue.Dequeue();
            foreach (bool tms in new[] { false, true })
            {
                var next = TapChainModel.NextState(s, tms);
                if (next == from || previous.ContainsKey(next)) continue;
                previous[next] = (s, tms);
                queue.Enqueue(next);
            }
        }
        var path = new Stack<bool>();
        for (var s = target; s != from; s = previous[s].From) path.Push(previous[s].Tms);
        while (path.Count > 0) Chain.Clock(path.Pop(), false);
        _state = target;
    }

    private TapState State()
    {
        if (_state is null)
        {
            for (int i = 0; i < 5; i++) Chain.Clock(true, false);
            _state = TapState.TestLogicReset;
        }
        return _state.Value;
    }

    private void Drive(LineId line, bool asserted)
    {
        bool changed = Levels.GetValueOrDefault(line) != asserted;
        Levels[line] = asserted;

        if (changed)
            OutputChanged?.Invoke(line, asserted);
    }

    private void RequireLine(LineId line)
    {
        if (!_lines.Contains(line)) throw new ArgumentException($"this adapter has no line {line}", nameof(line));
    }
}
