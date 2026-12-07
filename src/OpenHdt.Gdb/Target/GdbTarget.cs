using System.Text;
using OpenHdt.Bits;
using OpenHdt.Database.Model;
using OpenHdt.Gdb.Registers;
using OpenHdt.Session;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Memory;
using OpenHdt.Session.Run;

namespace OpenHdt.Gdb.Target;

/// <summary>
/// The packets of GDB over the session, a thread per core, all-stop: a step moves the core of its thread, a resume every
/// core. Registers and memory are those of the thread of Hg. A stop is reported with its thread and its reason: rIP is
/// already at the instruction of an INT3 or an execute breakpoint [H], and without swbreak/hwbreak GDB would take 1 off
/// the PC. The registers are those of the description chosen for the connection, i386 or x86-64.
/// </summary>
internal sealed class GdbTarget(IHdtSession session, GdbRegisters registers, GdbMemory memory, GdbProgramCounter pc, GdbMonitor monitor,
    GdbThreads threads, Action<string> log)
{
    public const int PacketSize = 0x4000;

    private const string Supported =
        "PacketSize=4000;qXfer:features:read+;swbreak+;hwbreak+;QStartNoAckMode+;vContSupported+";

    /// <summary>The answer to <c>?</c>: the reason of the last stop.</summary>
    public string LastStop { get; set; } = "T05thread:1;";

    public async ValueTask<GdbAction> HandleAsync(byte[] packet, CancellationToken ct)
    {
        string text = Encoding.Latin1.GetString(packet);
        try
        {
            return await DispatchAsync(text, packet, ct);
        }
        catch (Exception e)
        {
            log($"{Short(text)}: {e.GetType().Name}: {e.Message}");

            return GdbAction.Reply(ErrorOf(e));
        }
    }

    /// <summary>
    /// The stop reply of a stop the session found, kept for <c>?</c>: the thread of the core that stopped becomes the
    /// current one; with two cores stopped the session names the first.
    /// </summary>
    public string StopReply(StopResult? stop)
    {
        int thread = threads.Stopped(stop);
        string reason = stop?.Hit switch
        {
            { Kind: BreakpointKind.Software } => "swbreak:;",
            { Kind: BreakpointKind.Execute } => "hwbreak:;",
            { Kind: BreakpointKind.Write } hit => $"watch:{hit.Address:x};",
            { Kind: BreakpointKind.Access } hit => $"awatch:{hit.Address:x};",
            _ => "",
        };
        LastStop = $"T05thread:{thread:x};{reason}";

        return LastStop;
    }

    /// <summary>The stop reply of a halt on Ctrl-C: the current thread stays.</summary>
    public string Interrupted() => LastStop = $"T02thread:{threads.Current:x};";

    private async ValueTask<GdbAction> DispatchAsync(string text, byte[] packet, CancellationToken ct)
    {
        if (text.StartsWith("qSupported", StringComparison.Ordinal))
            return GdbAction.Reply(Supported);

        if (text == "QStartNoAckMode")
            return GdbAction.NoAck;

        if (text.StartsWith("qXfer:features:read:", StringComparison.Ordinal))
            return GdbAction.Reply(Features(text["qXfer:features:read:".Length..]));

        if (text.StartsWith("qRcmd,", StringComparison.Ordinal))
            return await MonitorAsync(text["qRcmd,".Length..], ct);

        if (text.StartsWith("vCont", StringComparison.Ordinal))
            return await ContinueOrStepAsync(text, ct);

        if (text.StartsWith("qThreadExtraInfo,", StringComparison.Ordinal))
            return GdbAction.Reply(GdbHex.Of(GdbThreads.Describe(GdbThreads.Parse(text["qThreadExtraInfo,".Length..]))));

        switch (text)
        {
            case "?":
                return GdbAction.Reply(LastStop);
            case "qAttached":
                return GdbAction.Reply("1");
            case "qC":
                return GdbAction.Reply($"QC{threads.Current:x}");
            case "qfThreadInfo":
                return GdbAction.Reply(await threads.ListAsync(ct));
            case "qsThreadInfo":
                return GdbAction.Reply("l");
            case "g":
                return GdbAction.Reply(await ReadAllAsync(ct));
            case "D" or "D;1":
                return GdbAction.Detach;
            case "k":
                return GdbAction.Kill;
        }

        if (text.Length == 0)
            return GdbAction.Reply("");

        string arguments = text[1..];
        switch (text[0])
        {
            case 'H' when arguments.Length > 0:
                return GdbAction.Reply(await SelectThreadAsync(arguments, ct));
            case 'T':
                return GdbAction.Reply(await threads.IsAliveAsync(GdbThreads.Parse(arguments), ct) ? "OK" : "E01");
            case 'G':
                await WriteAllAsync(arguments, ct);

                return GdbAction.Reply("OK");
            case 'p':
                return GdbAction.Reply(await ReadOneAsync((int)GdbHex.Number(arguments), ct));
            case 'P':
                await WriteOneAsync(arguments, ct);

                return GdbAction.Reply("OK");
            case 'm':
                return GdbAction.Reply(await ReadMemoryAsync(arguments, ct));
            case 'M':
                await WriteMemoryAsync(arguments, ct);

                return GdbAction.Reply("OK");
            case 'X':
                await WriteBinaryAsync(packet, ct);

                return GdbAction.Reply("OK");
            case 'c':
                return await ContinueAsync(arguments, ct);
            case 's':
                return await StepAsync(arguments, ct);
            case 'Z':
                return GdbAction.Reply(await BreakpointAsync(arguments, set: true, ct));
            case 'z':
                return GdbAction.Reply(await BreakpointAsync(arguments, set: false, ct));
            default:
                return GdbAction.Reply("");
        }
    }

    // ---- threads

    private async ValueTask<string> SelectThreadAsync(string arguments, CancellationToken ct)
    {
        try
        {
            await threads.SelectAsync(arguments[0], arguments[1..], ct);

            return "OK";
        }
        catch (ArgumentException)
        {
            return "E01";
        }
    }

    // ---- run

    private async ValueTask<GdbAction> ContinueOrStepAsync(string text, CancellationToken ct)
    {
        if (text == "vCont?")
            return GdbAction.Reply("vCont;c;C;s;S");

        if (!text.StartsWith("vCont;", StringComparison.Ordinal))
            return GdbAction.Reply("");

        // action[:thread] by ';'; a signal of C and S has nowhere to go. A step moves its core only, the others stand
        // even when GDB lets them continue: the session runs every core or none
        var actions = text["vCont;".Length..].Split(';', StringSplitOptions.RemoveEmptyEntries);
        var step = actions.FirstOrDefault(a => a[0] is 's' or 'S');
        if (step is not null)
        {
            int colon = step.IndexOf(':', StringComparison.Ordinal);

            return await StepThreadAsync(colon < 0 ? threads.StepThread : GdbThreads.Parse(step[(colon + 1)..]), "", ct);
        }

        return actions.Any(a => a[0] is 'c' or 'C') ? await ContinueAsync("", ct) : GdbAction.Reply("");
    }

    private async ValueTask<GdbAction> ContinueAsync(string address, CancellationToken ct)
    {
        await GoToAsync(address, ct);
        Forget();

        return GdbAction.Continue;
    }

    private ValueTask<GdbAction> StepAsync(string address, CancellationToken ct) => StepThreadAsync(threads.StepThread, address, ct);

    // the thread stepped becomes the current one, as GDB takes it from the reply
    private async ValueTask<GdbAction> StepThreadAsync(int thread, string address, CancellationToken ct)
    {
        var core = await threads.CoreOfAsync(thread, ct);
        threads.Stepped(thread);
        await GoToAsync(address, ct);
        Forget();
        await session.Run.StepAsync(1, core, ct);
        LastStop = $"T05thread:{thread:x};";

        return GdbAction.Reply(LastStop);
    }

    private async ValueTask GoToAsync(string address, CancellationToken ct)
    {
        if (address.Length > 0)
            await pc.WriteAsync(GdbHex.Number(address), ct);
    }

    // what was read for the stop goes with it
    private void Forget() => pc.Forget();

    // ---- registers

    private async ValueTask<string> ReadAllAsync(CancellationToken ct)
    {
        var text = new StringBuilder();
        foreach (var register in registers.All)
            text.Append(await ReadRegisterAsync(register, ct));

        return text.ToString();
    }

    private async ValueTask<string> ReadOneAsync(int number, CancellationToken ct)
    {
        if (number < 0 || number >= registers.All.Count)
            throw new ArgumentOutOfRangeException(nameof(number), $"no register {number:x}");

        return await ReadRegisterAsync(registers.All[number], ct);
    }

    private async ValueTask<string> ReadRegisterAsync(GdbRegister register, CancellationToken ct)
    {
        if (!register.IsAvailable)
            return GdbHex.Unavailable(register.Bytes);

        return GdbHex.Register(await ValueAsync(register, ct), register.Bytes);
    }

    // the PC by the mode of the program counter; a GPR to the width of the description (the low 32 bits of a GPR of K8
    // under i386), the 16 bits of a selector
    private async ValueTask<ulong> ValueAsync(GdbRegister register, CancellationToken ct)
    {
        if (register == registers.Pc)
            return await pc.ReadAsync(ct);

        if (register.Space == RegisterSpace.Gpr)
            return (await session.Registers.ReadGprAsync(register.SessionName!, threads.Core, ct)).ToUInt64() & Mask(register.Bits);

        ulong value = (await session.Registers.ReadSrbAsync(register.SessionName!, threads.Core, ct)).ToUInt64();

        return value & Mask(register.Feature == GdbRegisters.Core ? 16 : register.Bits);
    }

    private static ulong Mask(int bits) => bits >= 64 ? ulong.MaxValue : (1UL << bits) - 1;

    private async ValueTask WriteOneAsync(string arguments, CancellationToken ct)
    {
        int equals = arguments.IndexOf('=', StringComparison.Ordinal);
        if (equals < 0)
            throw new FormatException("P needs n=value");

        int number = (int)GdbHex.Number(arguments[..equals]);
        if (number < 0 || number >= registers.All.Count)
            throw new ArgumentOutOfRangeException(nameof(arguments), $"no register {number:x}");

        var register = registers.All[number];
        if (GdbHex.RegisterValue(arguments[(equals + 1)..]) is { } value && register.IsAvailable)
            await WriteRegisterAsync(register, value, ct);
    }

    // G carries every register: only the ones that differ are written, so that an unchanged selector is no refusal
    private async ValueTask WriteAllAsync(string hex, CancellationToken ct)
    {
        int at = 0;
        foreach (var register in registers.All)
        {
            int digits = register.Bytes * 2;
            if (at + digits > hex.Length)
                break;

            ulong? value = GdbHex.RegisterValue(hex.Substring(at, digits));
            at += digits;
            if (value is { } v && register.IsAvailable && v != await ValueAsync(register, ct))
                await WriteRegisterAsync(register, v, ct);
        }
    }

    private async ValueTask WriteRegisterAsync(GdbRegister register, ulong value, CancellationToken ct)
    {
        if (register == registers.Pc)
        {
            await pc.WriteAsync(value, ct);

            return;
        }

        // a selector alone does not move the segment: the base and the other copies would stay as they were; CR0, the
        // hidden part of CS and the FS and GS bases are there to be seen
        if (register.Space == RegisterSpace.Srb || register.ReadOnly)
        {
            if ((value & Mask(register.Bits)) == await ValueAsync(register, ct))
                return;

            throw new NotSupportedException($"{register.Name}: writing it is not supported");
        }

        // the bits beyond the description (the high half of a GPR of K8 under i386) stay as they are
        ulong mask = Mask(register.Bits);
        var old = await session.Registers.ReadGprAsync(register.SessionName!, threads.Core, ct);
        ulong kept = old.ToUInt64() & ~mask;
        await session.Registers.WriteGprAsync(register.SessionName!, BitString.FromUInt128(kept | (value & mask), old.Length),
            threads.Core, ct);
    }

    // ---- memory

    private async ValueTask<string> ReadMemoryAsync(string arguments, CancellationToken ct)
    {
        var (address, length) = AddressAndLength(arguments);

        return GdbHex.Of(await memory.ReadAsync(address, length, ct));
    }

    private async ValueTask WriteMemoryAsync(string arguments, CancellationToken ct)
    {
        int colon = arguments.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0)
            throw new FormatException("M needs addr,length:data");

        var (address, length) = AddressAndLength(arguments[..colon]);
        var data = GdbHex.Bytes(arguments[(colon + 1)..]);
        if (data.Length != length)
            throw new FormatException($"M: {data.Length} bytes for a length of {length}");

        await memory.WriteAsync(address, data, ct);
    }

    // the data of X is binary, already unescaped: taken from the packet itself, not from its text
    private async ValueTask WriteBinaryAsync(byte[] packet, CancellationToken ct)
    {
        int colon = Array.IndexOf(packet, (byte)':');
        if (colon < 0)
            throw new FormatException("X needs addr,length:data");

        var (address, length) = AddressAndLength(Encoding.Latin1.GetString(packet, 1, colon - 1));
        var data = packet.AsMemory(colon + 1);
        if (data.Length != length)
            throw new FormatException($"X: {data.Length} bytes for a length of {length}");

        if (length > 0)
            await memory.WriteAsync(address, data, ct);
    }

    private static (ulong Address, int Length) AddressAndLength(string arguments)
    {
        int comma = arguments.IndexOf(',', StringComparison.Ordinal);
        if (comma < 0)
            throw new FormatException("addr,length expected");

        ulong length = GdbHex.Number(arguments[(comma + 1)..]);
        if (length > PacketSize)
            throw new ArgumentOutOfRangeException(nameof(arguments), $"{length:x} bytes is more than a packet");

        return (GdbHex.Number(arguments[..comma]), (int)length);
    }

    // ---- breakpoints

    private async ValueTask<string> BreakpointAsync(string arguments, bool set, CancellationToken ct)
    {
        // type,addr,kind[;conditions]: conditions are not offered in qSupported
        var parts = arguments.Split(';')[0].Split(',');
        if (parts.Length < 3)
            throw new FormatException("Z needs type,addr,kind");

        ulong address = GdbHex.Number(parts[1]);
        int length = (int)GdbHex.Number(parts[2]);
        // under x86-64 the session checks the address (canonical on K8)
        if (!registers.Is64 && address > uint.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(arguments), $"{address:x} is beyond 32 bits");

        // x86 has no read-only watch: Z3 is not supported, which GDB understands from the empty reply
        BreakpointKind? kind = parts[0] switch
        {
            "0" => BreakpointKind.Software,
            "1" => BreakpointKind.Execute,
            "2" => BreakpointKind.Write,
            "4" => BreakpointKind.Access,
            _ => null,
        };
        if (kind is not { } what)
            return "";

        if (what is BreakpointKind.Software or BreakpointKind.Execute)
            length = 1;

        if (registers.Is64 && length == 8)
        {
            await WatchOf8Async(what, address, set, ct);

            return "OK";
        }

        if (set)
            await session.Breakpoints.SetAsync(what, address, length, ct: ct);
        else
            await session.Breakpoints.ClearAsync(what, address, ct);

        return "OK";
    }

    // a long or a pointer of 64-bit code is watched by 8 bytes, which the session does not set: two of 4, two of the four
    // debug registers. A hit names its half, and GDB only checks that the address is within the watch
    private async ValueTask WatchOf8Async(BreakpointKind kind, ulong address, bool set, CancellationToken ct)
    {
        if (address % 8 != 0)
            throw new NotSupportedException($"a watch of 8 bytes at {address:x}: the address must be aligned to 8");

        if (!set)
        {
            await session.Breakpoints.ClearAsync(kind, address, ct);
            await session.Breakpoints.ClearAsync(kind, address + 4, ct);

            return;
        }

        await session.Breakpoints.SetAsync(kind, address, 4, ct: ct);
        try
        {
            await session.Breakpoints.SetAsync(kind, address + 4, 4, ct: ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            await session.Breakpoints.ClearAsync(kind, address, ct);

            throw;
        }
    }

    // ---- queries

    private string Features(string arguments)
    {
        // annex:offset,length
        int colon = arguments.IndexOf(':', StringComparison.Ordinal);
        if (colon < 0 || arguments[..colon] != TargetDescription.Annex)
            return "E00";

        var (offset, length) = AddressAndLength(arguments[(colon + 1)..]);
        string xml = registers.Xml;
        if (offset >= (ulong)xml.Length)
            return "l";

        int start = (int)offset;
        int count = Math.Min(length, xml.Length - start);

        return (start + count >= xml.Length ? "l" : "m") + xml.Substring(start, count);
    }

    private async ValueTask<GdbAction> MonitorAsync(string hex, CancellationToken ct)
    {
        string command = Encoding.Latin1.GetString(GdbHex.Bytes(hex));
        IReadOnlyList<string> lines;
        try
        {
            lines = await monitor.RunAsync(command, ct);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // the text reaches the user of GDB; an E reply would only say "protocol error"
            log($"monitor {command}: {e.GetType().Name}: {e.Message}");
            lines = [$"error: {e.Message}"];
        }

        var replies = lines.Select(line => "O" + GdbHex.Of(line + "\n")).Append("OK");

        return GdbAction.Reply([.. replies]);
    }

    // ---- errors

    private static string ErrorOf(Exception e) => e switch
    {
        PageNotPresentException => "E14",
        FormatException or ArgumentException => "E02",
        InvalidOperationException => "E03",
        _ => "E01",
    };

    private static string Short(string text) => text.Length > 60 ? text[..60] + "…" : text;
}
