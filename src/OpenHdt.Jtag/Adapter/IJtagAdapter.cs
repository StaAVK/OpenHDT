using OpenHdt.Jtag.Queue;
using OpenHdt.Jtag.SideBand;

namespace OpenHdt.Jtag.Adapter;

/// <summary>
/// The boundary every JTAG adapter implements; the layers above use nothing else. The interface is asynchronous so that
/// network adapters (latency, timeouts, cancellation) fit; an adapter with a blocking driver runs synchronously and returns
/// a completed <see cref="ValueTask"/>. Not thread-safe: an adapter has one owner.
/// </summary>
public interface IJtagAdapter : IAsyncDisposable
{
    bool IsOpen { get; }

    /// <summary>The lines this adapter has. A layer that needs a line checks for it here when it connects.</summary>
    IReadOnlySet<LineId> Lines { get; }

    /// <summary>TCK as last programmed, in Hz; 0 before it has been set.</summary>
    int ClockHz { get; }

    /// <summary>Opens the device and takes over the lines; nothing is asserted.</summary>
    ValueTask OpenAsync(CancellationToken ct = default);

    /// <summary>Releases every output (in <see cref="LineId.ReleaseOrder"/>) and closes the device. Safe to call twice.</summary>
    ValueTask CloseAsync(CancellationToken ct = default);

    /// <summary>Programs TCK; returns the frequency really set, never above the request.</summary>
    ValueTask<int> SetClockAsync(int hz, CancellationToken ct = default);

    /// <summary>
    /// Runs the commands in order and then calls <see cref="JtagQueue.MarkExecuted"/>. On failure or cancellation it throws,
    /// the results of the queue are invalid, and the adapter treats the TAP state as unknown: the next queue starts with a
    /// TAP reset.
    /// </summary>
    ValueTask ExecuteAsync(JtagQueue queue, CancellationToken ct = default);
}
