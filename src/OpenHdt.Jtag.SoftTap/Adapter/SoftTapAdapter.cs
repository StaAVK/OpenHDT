using OpenHdt.Bits;
using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;
using OpenHdt.Jtag.SoftTap.Primitives;
using OpenHdt.Jtag.SoftTap.Tap;

namespace OpenHdt.Jtag.SoftTap.Adapter;

/// <summary>
/// Base class of adapters that only shift bits. It runs a queue through the TAP controller, which turns commands into
/// primitives; the derived class records the primitives and sends them in <see cref="FlushAsync"/>, the only place
/// where I/O happens. The primitives are implemented explicitly, so they are not part of the adapter's public surface.
/// </summary>
public abstract class SoftTapAdapter : IJtagAdapter, ITapPrimitives, ILinePrimitives
{
    protected SoftTapAdapter(ITapController? tap = null)
    {
        Tap = tap ?? new TapController();
    }

    protected ITapController Tap { get; }

    public abstract bool IsOpen { get; }

    public abstract IReadOnlySet<LineId> Lines { get; }

    public abstract int ClockHz { get; }

    public abstract ValueTask OpenAsync(CancellationToken ct = default);

    public abstract ValueTask CloseAsync(CancellationToken ct = default);

    public abstract ValueTask<int> SetClockAsync(int hz, CancellationToken ct = default);

    public async ValueTask ExecuteAsync(JtagQueue queue, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(queue);
        if (queue.IsExecuted) 
            throw new InvalidOperationException("the queue has already been executed; call Clear first");
            
        if (!IsOpen) 
            throw new JtagAdapterException(JtagAdapterError.NotOpen, "the adapter is not open");

        try
        {
            foreach (var command in queue.Commands)
            {
                ct.ThrowIfCancellationRequested();
                Record(command);
            }
            await FlushAsync(ct);
            queue.MarkExecuted();
        }
        catch
        {
            // whatever was recorded must not leak into the next queue, and the TAP may be anywhere now
            DiscardPending();
            Tap.Forget();
            throw;
        }
    }

    public virtual ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        return CloseAsync();
    }

    /// <summary>Sends everything recorded since the last flush and fills the result targets. The only place for I/O.</summary>
    protected abstract ValueTask FlushAsync(CancellationToken ct);

    /// <summary>Drops everything recorded since the last flush without sending it (after an error).</summary>
    protected abstract void DiscardPending();

    protected abstract void ClockTms(uint tms, int clocks, bool tdi, BitTarget? tdo);

    protected abstract void ShiftBits(BitString tdi, BitTarget? tdo);

    protected abstract void Idle(int clocks);

    protected abstract void SetLine(LineId line, bool asserted);

    protected abstract void ReadLine(ReadLineCommand target);

    void ITapPrimitives.ClockTms(uint tms, int clocks, bool tdi, BitTarget? tdo) => ClockTms(tms, clocks, tdi, tdo);

    void ITapPrimitives.ShiftBits(BitString tdi, BitTarget? tdo) => ShiftBits(tdi, tdo);

    void ITapPrimitives.Idle(int clocks) => Idle(clocks);

    void ILinePrimitives.SetLine(LineId line, bool asserted) => SetLine(line, asserted);

    void ILinePrimitives.ReadLine(ReadLineCommand target) => ReadLine(target);

    private void Record(JtagCommand command)
    {
        switch (command)
        {
            case ScanCommand scan:
                Tap.Scan(scan, this);
                break;
            case MoveCommand move:
                Tap.MoveTo(move.Target, this);
                break;
            case ResetTapCommand:
                Tap.Reset(this);
                break;
            case IdleCommand idle:
                Tap.Idle(idle.Clocks, this);
                break;
            case SetLineCommand set:
                RequireLine(set.Line);
                SetLine(set.Line, set.Asserted);
                break;
            case ReadLineCommand read:
                RequireLine(read.Line);
                ReadLine(read);
                break;
            default:
                throw new NotSupportedException($"unknown command {command.GetType().Name}");
        }
    }

    private void RequireLine(LineId line)
    {
        if (!Lines.Contains(line)) throw new ArgumentException($"this adapter has no line {line}", nameof(line));
    }
}
