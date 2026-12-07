using System.Diagnostics;
using OpenHdt.Jtag.Errors;
using OpenHdt.Jtag.Ftdi.Lock;

namespace OpenHdt.Jtag.Ftdi.Tests.Lock;

/// <summary>
/// The adapter lock on real mutexes of the operating system, each test with a name of its own: never the
/// mutex of the real adapter. Two locks of one name stand for two processes.
/// </summary>
public sealed class NamedMutexLockTests
{
    private static readonly TimeSpan Long = TimeSpan.FromSeconds(10);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static string UniqueName() => $@"Local\OpenHdt.Test.{Guid.NewGuid():N}";

    [Fact]
    public void AHeldLockMakesTheOtherWaitAndGiveUpAsBusy()
    {
        string name = UniqueName();
        using var first = new NamedMutexLock(name);
        using var second = new NamedMutexLock(name);
        first.Acquire(Long, Ct);
        var clock = Stopwatch.StartNew();

        var e = Assert.Throws<JtagAdapterException>(() => second.Acquire(TimeSpan.FromMilliseconds(200), Ct));

        Assert.Equal(JtagAdapterError.Busy, e.Error);
        Assert.True(clock.Elapsed >= TimeSpan.FromMilliseconds(150), $"gave up after {clock.ElapsedMilliseconds} ms");
        Assert.False(second.IsHeld);
        Assert.True(first.IsHeld);
    }

    [Fact]
    public async Task AWaitingLockTakesItOnceTheOtherGivesItBack()
    {
        string name = UniqueName();
        using var first = new NamedMutexLock(name);
        using var second = new NamedMutexLock(name);
        first.Acquire(Long, Ct);

        var waiting = Task.Run(() => second.Acquire(Long, Ct), Ct);
        await Task.Delay(100, Ct);
        Assert.False(waiting.IsCompleted);
        first.Release();
        await waiting;

        Assert.True(second.IsHeld);
        Assert.False(first.IsHeld);
    }

    [Fact]
    public async Task ReleasingFromAnotherThreadGivesTheMutexBack()
    {
        // the adapter may be closed after an await, on another thread than the one that opened it
        string name = UniqueName();
        using var first = new NamedMutexLock(name);
        using var second = new NamedMutexLock(name);
        first.Acquire(Long, Ct);

        await Task.Run(first.Release, Ct);
        second.Acquire(TimeSpan.FromSeconds(1), Ct);

        Assert.True(second.IsHeld);
    }

    [Fact]
    public void AMutexLeftByADeadOwnerIsTaken()
    {
        string name = UniqueName();
        Mutex? left = null;
        var dead = new Thread(() => left = new Mutex(initiallyOwned: true, name));  // ends without giving it back
        dead.Start();
        dead.Join();
        using var next = new NamedMutexLock(name);

        next.Acquire(TimeSpan.FromSeconds(1), Ct);

        Assert.True(next.IsHeld);
        // the handle stays open, so the mutex is abandoned rather than gone
        GC.KeepAlive(left);
    }

    [Fact]
    public async Task WaitingIsCancelled()
    {
        string name = UniqueName();
        using var first = new NamedMutexLock(name);
        using var second = new NamedMutexLock(name);
        first.Acquire(Long, Ct);
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Ct);

        var waiting = Task.Run(() => second.Acquire(Long, cancel.Token), Ct);
        await Task.Delay(100, Ct);
        await cancel.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting);
        Assert.False(second.IsHeld);
    }

    [Fact]
    public void AcquiringTwiceTakesItOnceAndOneReleaseGivesItBack()
    {
        string name = UniqueName();
        using var first = new NamedMutexLock(name);
        using var second = new NamedMutexLock(name);

        first.Acquire(Long, Ct);
        first.Acquire(Long, Ct);
        first.Release();
        second.Acquire(TimeSpan.FromSeconds(1), Ct);

        Assert.True(second.IsHeld);
    }
}
