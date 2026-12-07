using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Lease;

namespace OpenHdt.Session.Run;

/// <summary>
/// Watches a CPU let run: polls DBRDY, lets the stops of a condition that does not hold run on, keeps the first stop to
/// report and ends there. A cycle (the poll, the analysis, the resume) is never cut in the middle: <see cref="StopAsync"/>
/// waits for it, so the CPU is never left with DR6 read but not cleared, or halted on a stop meant to be skipped.
/// DBRDY rises when any core comes into HDT, and a breakpoint of one core leaves the others running [H]: every stop
/// halts the package by DBREQ# first, so that all cores stand and all are analysed.
/// </summary>
internal sealed class StopWatcher(IHdtCpu cpu, ShortState state, StopAnalyzer analyzer, TimeSpan interval)
{
    private readonly object _sync = new();
    private Task? _loop;
    private CancellationTokenSource? _stop;
    private StopResult? _lastStop;
    private Exception? _fault;

    public bool IsRunning
    {
        get
        {
            lock (_sync)
                return _loop is { IsCompleted: false };
        }
    }

    /// <summary>The last stop to report: the one the watcher caught, or the one a halt found.</summary>
    public StopResult? LastStop
    {
        get
        {
            lock (_sync)
                return _lastStop;
        }
        set
        {
            lock (_sync)
                _lastStop = value;
        }
    }

    /// <summary>Starts watching, unless it watches already; a fault of an earlier watch is dropped.</summary>
    public void Start()
    {
        lock (_sync)
        {
            if (_loop is { IsCompleted: false })
                return;

            _fault = null;
            _stop?.Dispose();
            _stop = new CancellationTokenSource();
            var stop = _stop.Token;
            _loop = Task.Run(() => WatchAsync(stop));
        }
    }

    /// <summary>Ends the watch after the cycle under way; returns when no cycle runs any more.</summary>
    public async ValueTask StopAsync()
    {
        Task? loop;
        lock (_sync)
        {
            loop = _loop;
            _stop?.Cancel();
        }

        if (loop is not null)
            await loop;
    }

    /// <summary>Waits until the watch ends by itself or <paramref name="timeout"/> passes.</summary>
    public async ValueTask WaitAsync(TimeSpan timeout, CancellationToken ct)
    {
        Task? loop;
        lock (_sync)
            loop = _loop;

        if (loop is null)
            return;

        using var delay = CancellationTokenSource.CreateLinkedTokenSource(ct);
        await Task.WhenAny(loop, Task.Delay(timeout, delay.Token));
        await delay.CancelAsync();
        ct.ThrowIfCancellationRequested();
    }

    /// <summary>The error that ended the last watch, taken once.</summary>
    public Exception? TakeFault()
    {
        lock (_sync)
        {
            var fault = _fault;
            _fault = null;

            return fault;
        }
    }

    // the token only ends the wait between polls; the cycles themselves run to the end
    private async Task WatchAsync(CancellationToken stop)
    {
        try
        {
            while (!stop.IsCancellationRequested)
            {
                if (await cpu.IsHaltedAsync(CancellationToken.None))
                {
                    await cpu.HaltAsync(CancellationToken.None);
                    if (await analyzer.AnalyzeAsync(checkCondition: true, CancellationToken.None) is { } found)
                    {
                        LastStop = found;

                        return;
                    }

                    // only write and access breakpoints have conditions: traps after the instruction, which need no RF.
                    // The analysis wrote DR6, and rFLAGS for a stray TF: RESUME would not take rFLAGS
                    var code = state.ContextWritten ? HdtResumeKind.ResumeIp : HdtResumeKind.Resume;
                    await cpu.ResumeAsync(code, CancellationToken.None);
                    state.Taken(CoreSelection.All);
                }

                try
                {
                    await Task.Delay(interval, stop);
                }
                catch (OperationCanceledException)
                {
                    return;
                }
            }
        }
        catch (Exception e)
        {
            lock (_sync)
                _fault = e;
        }
    }
}
