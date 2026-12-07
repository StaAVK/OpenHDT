namespace OpenHdt.Jtag.Ftdi.Lock;

/// <summary>
/// Who may use the adapter right now, across processes: taken before the device is opened, given back after
/// it is closed. Behind an interface for the same reason as <see cref="Device.IFtdiPort"/>: tests must not take the lock
/// of the real adapter.
/// </summary>
public interface IAdapterLock : IDisposable
{
    bool IsHeld { get; }

    /// <summary>Waits until the lock is free and takes it; does nothing when it is already held.</summary>
    /// <exception cref="Errors.JtagAdapterException">Not free within <paramref name="timeout"/>
    /// (<see cref="Errors.JtagAdapterError.Busy"/>).</exception>
    /// <exception cref="OperationCanceledException">Cancelled while waiting.</exception>
    void Acquire(TimeSpan timeout, CancellationToken ct);

    /// <summary>Gives the lock back; does nothing when it is not held. Callable from any thread.</summary>
    void Release();
}
