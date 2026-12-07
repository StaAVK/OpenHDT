using OpenHdt.Jtag.Errors;

namespace OpenHdt.Jtag.Ftdi.Lock;

/// <summary>
/// The adapter lock as a named mutex. The operating system gives the mutex up however the owning process ends,
/// so a killed owner never keeps the adapter. A mutex belongs to the thread that took it, and an <c>await</c> may go on on
/// another thread, so a thread of this lock takes the mutex, holds it and gives it back itself.
/// </summary>
public sealed class NamedMutexLock : IAdapterLock
{
    /// <summary>One adapter per machine.</summary>
    public const string AdapterName = @"Global\OpenHdt.Adapter";

    private readonly string _name;
    private readonly object _gate = new();
    private Thread? _owner;
    private ManualResetEventSlim? _release;

    public NamedMutexLock(string name = AdapterName)
    {
        ArgumentException.ThrowIfNullOrEmpty(name);
        _name = name;
    }

    public bool IsHeld
    {
        get
        {
            lock (_gate)
                return _owner is not null;
        }
    }

    public void Acquire(TimeSpan timeout, CancellationToken ct)
    {
        lock (_gate)
        {
            if (_owner is not null)
                return;

            // a free mutex would win over an already cancelled token in WaitAny
            ct.ThrowIfCancellationRequested();
            var release = new ManualResetEventSlim();
            var outcome = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            var owner = new Thread(() => Own(release, outcome, timeout, ct)) { IsBackground = true, Name = "OpenHdt adapter lock" };
            owner.Start();

            bool taken;
            try
            {
                taken = outcome.Task.GetAwaiter().GetResult();
            }
            catch
            {
                owner.Join();
                release.Dispose();
                throw;
            }

            if (!taken)
            {
                owner.Join();
                release.Dispose();
                throw new JtagAdapterException(JtagAdapterError.Busy,
                    $"the adapter is held by another OpenHDT process; not free within {timeout.TotalSeconds:0.#} s");
            }

            _owner = owner;
            _release = release;
        }
    }

    public void Release()
    {
        lock (_gate)
        {
            if (_owner is null)
                return;

            _release!.Set();
            _owner.Join();
            _release.Dispose();
            _owner = null;
            _release = null;
        }
    }

    public void Dispose() => Release();

    // the body of the owner thread: take the mutex, report, hold it until released, give it back on this same thread
    private void Own(ManualResetEventSlim release, TaskCompletionSource<bool> outcome, TimeSpan timeout, CancellationToken ct)
    {
        Mutex mutex;
        try
        {
            mutex = new Mutex(initiallyOwned: false, _name);
        }
        catch (Exception e)
        {
            outcome.SetException(e);
            return;
        }

        using (mutex)
        {
            bool taken;
            try
            {
                taken = WaitHandle.WaitAny([mutex, ct.WaitHandle], timeout) == 0;
            }
            catch (AbandonedMutexException)
            {
                // the previous owner died holding it: the mutex is ours now, the chip is adopted as after a killed process
                taken = true;
            }

            if (!taken && ct.IsCancellationRequested)
            {
                outcome.SetException(new OperationCanceledException(ct));
                return;
            }

            outcome.SetResult(taken);
            if (!taken)
                return;

            release.Wait();
            mutex.ReleaseMutex();
        }
    }
}
