using OpenHdt.Hdt.Frames;

namespace OpenHdt.Session.Smm;

/// <summary>SMM by HDT SMI and RSM; <c>cores</c>: null is core 0, or one core, or all.</summary>
public interface ISmmService
{
    /// <summary>SMI to the cores, then a halt of the package at once, before the handler gets far.</summary>
    /// <exception cref="InvalidOperationException">A core is not in SMM afterwards; the CPU stays halted.</exception>
    ValueTask EnterAsync(CoreSelection? cores = null, CancellationToken ct = default);

    /// <summary>
    /// RSM to each core, one by one: it runs on from where the SMI came. Every other core is let go as by a resume, so
    /// the whole CPU runs afterwards, as after a resume of the run service: the stop is forgotten, software breakpoints
    /// go into memory, the watch starts.
    /// </summary>
    /// <exception cref="InvalidOperationException">A core is not in SMM by DebugStatus: RSM outside it breaks the board
    /// [H], so none is sent and the CPU stays halted.</exception>
    ValueTask LeaveAsync(CoreSelection? cores = null, CancellationToken ct = default);
}
