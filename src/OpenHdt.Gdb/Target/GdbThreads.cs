using OpenHdt.Hdt.Frames;
using OpenHdt.Session;
using OpenHdt.Session.Run;

namespace OpenHdt.Gdb.Target;

/// <summary>
/// The cores as threads of GDB: core n is thread n + 1, 0 and -1 being "any" and "all" in RSP. The thread of Hg picks the
/// core of registers, memory and the snapshot of CS; the thread of Hc the core a step without a thread goes to. All
/// cores stand or all run: a step moves one core, a resume every core.
/// </summary>
internal sealed class GdbThreads(IHdtSession session)
{
    private int? _count;

    /// <summary>The thread of Hg; after a stop the one that stopped.</summary>
    public int Current { get; private set; } = 1;

    /// <summary>The thread of Hc; 0 follows <see cref="Current"/>.</summary>
    public int Stepping { get; private set; }

    /// <summary>The core of <see cref="Current"/>.</summary>
    public CoreSelection Core => CoreSelection.Single(Current - 1);

    /// <summary>The thread a step without one in the packet goes to.</summary>
    public int StepThread => Stepping == 0 ? Current : Stepping;

    public async ValueTask<int> CountAsync(CancellationToken ct) => _count ??= await session.ReadCoreCountAsync(ct);

    /// <summary>Hg or Hc: 0 and -1 change nothing, but -1 makes a step follow Hg again.</summary>
    /// <exception cref="ArgumentException">No such thread.</exception>
    public async ValueTask SelectAsync(char operation, string id, CancellationToken ct)
    {
        int thread = Parse(id);
        if (thread > 0 && !await IsAliveAsync(thread, ct))
            throw new ArgumentException($"no thread {id}", nameof(id));

        if (operation == 'g' && thread > 0)
            Current = thread;
        else if (operation == 'c')
            Stepping = Math.Max(thread, 0);
    }

    public async ValueTask<bool> IsAliveAsync(int thread, CancellationToken ct) => thread >= 1 && thread <= await CountAsync(ct);

    /// <summary>The reply to qfThreadInfo: every thread, in hex.</summary>
    public async ValueTask<string> ListAsync(CancellationToken ct) =>
        "m" + string.Join(',', Enumerable.Range(1, await CountAsync(ct)).Select(n => n.ToString("x")));

    /// <summary>The text of qThreadExtraInfo, shown by info threads.</summary>
    public static string Describe(int thread) => $"core {thread - 1}";

    /// <summary>The core of a thread of a packet.</summary>
    /// <exception cref="ArgumentException">No such thread.</exception>
    public async ValueTask<CoreSelection> CoreOfAsync(int thread, CancellationToken ct)
    {
        if (!await IsAliveAsync(thread, ct))
            throw new ArgumentException($"no thread {thread:x}", nameof(thread));

        return CoreSelection.Single(thread - 1);
    }

    /// <summary>The thread a stop names becomes the current one; a stop of no core keeps it.</summary>
    public int Stopped(StopResult? stop)
    {
        if (stop?.Core is { } core)
            Current = core + 1;

        return Current;
    }

    /// <summary>The thread a step moved becomes the current one.</summary>
    public void Stepped(int thread) => Current = thread;

    /// <summary>After a reset of the board: core 0, as at a new connection.</summary>
    public void ResetToFirst()
    {
        Current = 1;
        Stepping = 0;
    }

    /// <summary>A thread id of RSP, hex; -1 is "all".</summary>
    public static int Parse(string id) => id == "-1" ? -1 : checked((int)GdbHex.Number(id));
}
