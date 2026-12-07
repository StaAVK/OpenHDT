using OpenHdt.Jtag.Adapter;
using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Jtag.Tests.Fakes;

/// <summary>
/// Remembers every queue it is given. <see cref="OnExecute"/> plays the device: it may fill TDO buffers and line levels
/// before the queue is marked executed.
/// </summary>
internal sealed class RecordingAdapter : IJtagAdapter
{
    public List<JtagQueue> Executed { get; } = [];

    public Action<JtagQueue>? OnExecute { get; init; }

    public bool IsOpen { get; private set; } = true;

    public IReadOnlySet<LineId> Lines { get; init; } = new HashSet<LineId>();

    public int ClockHz { get; private set; }

    public ValueTask OpenAsync(CancellationToken ct = default)
    {
        IsOpen = true;
        return ValueTask.CompletedTask;
    }

    public ValueTask CloseAsync(CancellationToken ct = default)
    {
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
        OnExecute?.Invoke(queue);
        queue.MarkExecuted();
        Executed.Add(queue);
        return ValueTask.CompletedTask;
    }

    public ValueTask DisposeAsync() => CloseAsync();
}
