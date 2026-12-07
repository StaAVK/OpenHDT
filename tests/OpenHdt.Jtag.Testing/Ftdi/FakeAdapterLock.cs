using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Ftdi.Lock;

namespace OpenHdt.Jtag.Testing.Ftdi;

/// <summary>
/// The adapter lock of one test: never the lock of the real adapter, which a test must not take or wait for.
/// Writes <c>"lock"</c> and <c>"unlock"</c> into <paramref name="events"/>, the event list of the port, so that tests see
/// the order against opening and closing.
/// </summary>
public sealed class FakeAdapterLock(List<string>? events = null) : IAdapterLock
{
    /// <summary>Acquire fails as when another process does not give the adapter up.</summary>
    public bool Busy { get; set; }

    public bool IsHeld { get; private set; }

    public int Acquisitions { get; private set; }

    public void Acquire(TimeSpan timeout, CancellationToken ct)
    {
        if (IsHeld)
            return;

        ct.ThrowIfCancellationRequested();
        if (Busy)
            throw new JtagAdapterException(JtagAdapterError.Busy, "the adapter is held by another OpenHDT process");

        IsHeld = true;
        Acquisitions++;
        events?.Add("lock");
    }

    public void Release()
    {
        if (!IsHeld)
            return;

        IsHeld = false;
        events?.Add("unlock");
    }

    public void Dispose() => Release();
}
