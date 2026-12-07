using OpenHdt.Gdb.Rsp;
using OpenHdt.Gdb.Target;
using OpenHdt.Session;
using OpenHdt.Session.Run;

namespace OpenHdt.Gdb.Hosting;

/// <summary>
/// One client from its first packet to the end: packets one at a time, and while the CPU runs the wait for its stop or
/// for Ctrl-C. At the end the breakpoints of GDB go, the CPU runs on (but not after <c>k</c>) and the session is let go.
/// </summary>
internal sealed class GdbConnection(RspConnection rsp, GdbTarget target, IHdtSession session, Action<string> log)
{
    // short enough for Ctrl-C to feel at once, long enough not to keep a core busy
    private static readonly TimeSpan StopPoll = TimeSpan.FromMilliseconds(100);

    public async Task RunAsync(CancellationToken ct)
    {
        bool runOn = true;
        try
        {
            while (await rsp.ReadAsync(ct) is { } input)
            {
                // Ctrl-C while the CPU is halted: nothing to stop
                if (input.IsInterrupt)
                    continue;

                var action = await target.HandleAsync(input.Payload, ct);
                switch (action.Kind)
                {
                    case GdbActionKind.Reply:
                        foreach (string reply in action.Replies)
                            await rsp.SendAsync(reply, ct);

                        break;
                    case GdbActionKind.NoAck:
                        await rsp.SendAsync("OK", ct);
                        rsp.NoAck = true;

                        break;
                    case GdbActionKind.Continue:
                        await ContinueAsync(ct);

                        break;
                    case GdbActionKind.Detach:
                        await rsp.SendAsync("OK", ct);

                        return;
                    case GdbActionKind.Kill:
                        runOn = false;

                        return;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
        }
        catch (IOException e)
        {
            log($"the client went away: {e.Message}");
        }
        finally
        {
            await EndAsync(runOn);
        }
    }

    private async ValueTask ContinueAsync(CancellationToken ct)
    {
        try
        {
            await session.Run.ResumeAsync(ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            log($"resume: {e.GetType().Name}: {e.Message}");
            await rsp.SendAsync("E01", ct);

            return;
        }

        while (true)
        {
            StopResult? stop;
            try
            {
                stop = await session.Run.WaitStoppedAsync(StopPoll, ct);
            }
            catch (Exception e) when (e is not OperationCanceledException)
            {
                // GDB waits for a stop: it gets one where the CPU is now
                log($"the watch of the running CPU: {e.GetType().Name}: {e.Message}");
                await session.Run.HaltAsync(ct);
                await rsp.SendAsync(target.StopReply(null), ct);

                return;
            }

            if (stop is not null)
            {
                await rsp.SendAsync(target.StopReply(stop), ct);

                return;
            }

            if (rsp.TryTakeInterrupt())
            {
                await session.Run.HaltAsync(ct);
                await rsp.SendAsync(target.Interrupted(), ct);

                return;
            }

            if (rsp.IsClosed)
                return;
        }
    }

    // nothing of GDB stays behind: its breakpoints need a halted CPU, so a running one is halted for them
    private async ValueTask EndAsync(bool runOn)
    {
        try
        {
            bool running = await session.Run.ReadStateAsync(CancellationToken.None) != RunState.Halted;
            if (running)
                await session.Run.HaltAsync(CancellationToken.None);

            await session.Breakpoints.ClearAllAsync(CancellationToken.None);
            if (runOn)
                await session.Run.ResumeAsync(CancellationToken.None);
        }
        catch (Exception e)
        {
            log($"the end of the connection: {e.GetType().Name}: {e.Message}");
        }
        finally
        {
            await session.DisposeAsync();
        }
    }
}
