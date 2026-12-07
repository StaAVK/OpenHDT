using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Pipeline;

namespace OpenHdt.Hdt.Link;

/// <summary>
/// Delivers HDT batches to one CPU; <c>IHdtCpu</c> and the layers above use nothing else.
/// Owns whether the CPU is in HDT: that changes only through <see cref="HdtBatch.Enter"/> and <see cref="HdtBatch.Leave"/>.
/// Not thread-safe: a link has one owner, like <c>IJtagAdapter</c>.
/// </summary>
public interface IHdtLink
{
    /// <summary>The frame format of the CPU.</summary>
    IHdtFrameCodec Codec { get; }

    bool IsInHdt { get; }

    /// <summary>
    /// The link can reset the board: it runs <see cref="HdtBatch.SystemReset"/>. A batch with a system reset on a link
    /// without one fails with <see cref="NotSupportedException"/> before anything is sent.
    /// </summary>
    bool CanResetSystem { get; }

    /// <summary>
    /// Runs the batch once and then calls <see cref="HdtBatch.MarkExecuted"/>, also on failure. On failure the answers
    /// received so far stay readable.
    /// </summary>
    /// <exception cref="Errors.HdtException">An answer was not ready, or a command went to a CPU not in HDT.</exception>
    ValueTask ExecuteAsync(HdtBatch batch, CancellationToken ct = default);
}
