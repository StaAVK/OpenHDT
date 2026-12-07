using System.Net;
using System.Net.Sockets;
using OpenHdt.Database.Model;
using OpenHdt.Gdb.Registers;
using OpenHdt.Gdb.Rsp;
using OpenHdt.Gdb.Target;
using OpenHdt.Hdt.Frames;
using OpenHdt.Session;
using OpenHdt.Session.Mode;

namespace OpenHdt.Gdb.Hosting;

/// <summary>
/// Listens for GDB clients one at a time: the CPU is one and GDB takes the target for its own, so a second client is
/// closed at once. Each client gets a session of its own, opened at the connection with the CPU halted, and a target
/// description chosen then: the generation of the CPU is known only once the session is open.
/// </summary>
internal sealed class GdbServer(HdtSessionOptions options, IPEndPoint endpoint, bool trace, Action<string> log,
    GdbPcMode pcMode = GdbPcMode.Linear, GdbArchitecture architecture = GdbArchitecture.Auto)
{
    private readonly TcpListener _listener = new(endpoint);

    /// <summary>The address really listened on: the port is known only after the start when it was 0.</summary>
    public IPEndPoint LocalEndpoint => (IPEndPoint)_listener.LocalEndpoint;

    public void Start()
    {
        _listener.Start();
        log($"listening on {LocalEndpoint}");
    }

    /// <summary>Serves clients until <paramref name="ct"/>; the client being served ends as on a detach.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        Task current = Task.CompletedTask;
        try
        {
            while (!ct.IsCancellationRequested)
            {
                TcpClient client;
                try
                {
                    client = await _listener.AcceptTcpClientAsync(ct);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (!current.IsCompleted)
                {
                    log($"{client.Client.RemoteEndPoint} refused: a client is connected");
                    client.Dispose();

                    continue;
                }

                current = ServeAsync(client, ct);
            }
        }
        finally
        {
            _listener.Stop();
            await current;
        }
    }

    // the bits D and L of CS Attr. by the set of the CPU
    private GdbProgramCounter ProgramCounter(IHdtSession session, RegisterSetContent set, GdbThreads threads, GdbRegisters registers)
    {
        var attributes = set.Find(RegisterSpace.Srb, GdbProgramCounter.CsAttributes);

        return new GdbProgramCounter(session, threads, attributes.Field("D").Lo, attributes.Field("L").Lo, pcMode, registers.Is64);
    }

    // a CPU of 64 bits has a 64-bit rIP in its set; K7 has none
    private static bool Has64(RegisterSetContent set) => set.Find(RegisterSpace.Gpr, GdbProgramCounter.Ip).Bits >= 64;

    // auto: by core 0, halted already; x86-64 only in long mode, as GDB disassembles every code by it
    private async ValueTask<GdbRegisters> ChooseAsync(IHdtSession session, RegisterSetContent set, CancellationToken ct)
    {
        if (architecture != GdbArchitecture.Auto)
            return GdbRegisters.Of(architecture);

        if (!Has64(set))
            return GdbRegisters.I386;

        var mode = await session.Mode.ReadAsync(CoreSelection.Single(0), ct);

        return mode.Mode == CpuOperatingMode.Long ? GdbRegisters.X64 : GdbRegisters.I386;
    }

    private async Task ServeAsync(TcpClient client, CancellationToken ct)
    {
        var remote = client.Client.RemoteEndPoint;
        using (client)
        {
            try
            {
                client.NoDelay = true;
                log($"{remote} connected");

                IHdtSession session;
                try
                {
                    session = await HdtSession.OpenAsync(options, ct);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log($"{remote}: the session did not open: {e.GetType().Name}: {e.Message}");

                    return;
                }

                await using var rsp = new RspConnection(client.GetStream(), trace ? line => log(line) : null);
                var threads = new GdbThreads(session);
                var memory = new GdbMemory(session, threads);
                GdbRegisters registers;
                GdbProgramCounter pc;
                try
                {
                    // the session opened only with a set
                    var set = options.Database.LoadSet(session.Idcode)!;
                    if (architecture == GdbArchitecture.X64 && !Has64(set))
                    {
                        // what was asked is not served by another description: the client is closed, the CPU left as it is
                        log($"{remote} closed: --arch x86-64, but {session.GenerationName} has no 64-bit registers");
                        await session.DisposeAsync();

                        return;
                    }

                    // GDB expects a halted target as it attaches: its first questions are the registers
                    await session.Run.HaltAsync(ct);
                    registers = await ChooseAsync(session, set, ct);
                    pc = ProgramCounter(session, set, threads, registers);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    log($"{remote}: the CPU did not halt or its set lacks CS: {e.GetType().Name}: {e.Message}");
                    await session.DisposeAsync();

                    return;
                }

                log($"{remote}: target {registers.Option}");
                var monitor = new GdbMonitor(session, registers, memory, pc, threads);
                var target = new GdbTarget(session, registers, memory, pc, monitor, threads, log);
                await new GdbConnection(rsp, target, session, log).RunAsync(ct);
                log($"{remote} disconnected");
            }
            catch (Exception e)
            {
                log($"{remote}: {e.GetType().Name}: {e.Message}");
            }
        }
    }
}
