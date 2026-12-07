using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.CacheArrays;
using OpenHdt.Session.Memory;
using OpenHdt.Session.Mode;
using OpenHdt.Session.Pci;
using OpenHdt.Session.Raw;
using OpenHdt.Session.Registers;
using OpenHdt.Session.Run;
using OpenHdt.Session.Smm;

namespace OpenHdt.Session;

/// <summary>
/// One debugged CPU for one process: the only entry of MCP and the Python SDK. Single-threaded, as the link
/// and the adapter below it; the caller keeps the calls in order.
/// </summary>
/// <remarks>
/// Every service works through the lease: a call while the adapter is released takes it again first. Only
/// <see cref="ReleaseAsync"/> lets the adapter go.
/// </remarks>
public interface IHdtSession : IAsyncDisposable
{
    uint Idcode { get; }

    /// <summary>For messages: <c>K7</c>.</summary>
    string GenerationName { get; }

    /// <summary>The adapter is open and the adapter mutex of the machine is held.</summary>
    bool IsHeld { get; }

    /// <summary>Takes the adapter; a call that needs it does this by itself.</summary>
    /// <exception cref="InvalidOperationException">The adapter now reaches a board with another IDCODE.</exception>
    ValueTask AcquireAsync(CancellationToken ct = default);

    /// <summary>Closes the adapter for another process; the CPU stays as it is, halted or running.</summary>
    ValueTask ReleaseAsync(CancellationToken ct = default);

    /// <summary>
    /// The cores of the CPU: 1 on K7; on K8 by the northbridge, read from the halted CPU once for the session. The
    /// services take a mask of them (<c>CoreSelection</c>), null being core 0.
    /// </summary>
    ValueTask<int> ReadCoreCountAsync(CancellationToken ct = default);

    IRunService Run { get; }

    IModeService Mode { get; }

    ISmmService Smm { get; }

    IRegisterService Registers { get; }

    IMemoryService Memory { get; }

    IBreakpointService Breakpoints { get; }

    IPciService Pci { get; }

    ICacheArrayService CacheArrays { get; }

    IRawService Raw { get; }
}
