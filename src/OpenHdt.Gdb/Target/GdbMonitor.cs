using OpenHdt.Gdb.Registers;
using OpenHdt.Session;
using OpenHdt.Session.Mode;
using OpenHdt.Session.Run;

namespace OpenHdt.Gdb.Target;

/// <summary>The <c>monitor</c> commands of GDB: what RSP has no packet for and a firmware debug needs.</summary>
internal sealed class GdbMonitor(IHdtSession session, GdbRegisters registers, GdbMemory memory, GdbProgramCounter pc,
    GdbThreads threads)
{
    private static readonly string[] Help =
    [
        "monitor help                  this list",
        "monitor arch                  the target description of this connection and the mode of the CPU now",
        "monitor reset                 reset the board, the CPU halts at the reset vector; then 'flushregs'",
        "monitor memtype [auto|wb|uc|io]  how memory is reached: auto (by the memory map: MTRRs, IORRs, SMM, TOP_MEM), wb, uc, io (I/O side + UC)",
        "monitor msr <hex> [<hex>]     read an MSR of the core of the current thread, or write it and read it back",
        "monitor pc [linear|raw]       eip as CS base + rIP (linear, for GDB) or rIP itself (raw), and CS of the current thread",
    ];

    public async ValueTask<IReadOnlyList<string>> RunAsync(string command, CancellationToken ct)
    {
        var words = command.Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (words.Length == 0)
            return Help;

        return words[0] switch
        {
            "help" => Help,
            "arch" => await ArchitectureAsync(ct),
            "reset" => await ResetAsync(ct),
            "memtype" => MemoryType(words),
            "msr" => await MsrAsync(words, ct),
            "pc" => await ProgramCounterAsync(words, ct),
            _ => [$"unknown command '{words[0]}': monitor help lists them"],
        };
    }

    // the description holds for the whole connection: GDB reads target.xml only as it connects. kill, not disconnect: a
    // disconnect lets the CPU run, and the next connection would halt it somewhere else
    private async ValueTask<IReadOnlyList<string>> ArchitectureAsync(CancellationToken ct)
    {
        var mode = await session.Mode.ReadAsync(threads.Core, ct);
        string bits = mode.Code switch
        {
            CodeWidth.Bits64 => "64",
            CodeWidth.Bits32 => "32",
            _ => "16",
        };
        string text = $"arch {registers.Option}; core {threads.Core.Core} now: {mode.Mode.ToString().ToLowerInvariant()} mode, {bits}-bit code";
        if (registers.Is64 == (mode.Mode == CpuOperatingMode.Long))
            return [text];

        return [text, "the description is not for this mode: 'kill', then 'target remote' again (the CPU stays halted)"];
    }

    private async ValueTask<IReadOnlyList<string>> ResetAsync(CancellationToken ct)
    {
        await session.Run.ResetBoardAsync(ct);
        pc.Forget();
        threads.ResetToFirst();
        var at = await CodeAddress.ReadAsync(session.Registers, ct: ct);

        // the reset forgot every breakpoint of the session; GDB puts its own back before the next run
        return [$"board reset, the CPU is halted at {at}, thread 1; registers GDB holds are old: flushregs"];
    }

    private IReadOnlyList<string> MemoryType(string[] words)
    {
        if (words.Length > 1)
        {
            memory.Mode = words[1].ToLowerInvariant() switch
            {
                "auto" => GdbMemoryMode.Auto,
                "wb" => GdbMemoryMode.Wb,
                "uc" => GdbMemoryMode.Uc,
                "io" => GdbMemoryMode.Io,
                _ => throw new ArgumentException($"memtype is auto, wb, uc or io, not '{words[1]}'"),
            };
        }

        return [$"memtype {memory.Mode.ToString().ToLowerInvariant()}"];
    }

    private async ValueTask<IReadOnlyList<string>> ProgramCounterAsync(string[] words, CancellationToken ct)
    {
        if (words.Length > 1)
        {
            pc.Mode = words[1].ToLowerInvariant() switch
            {
                "linear" => GdbPcMode.Linear,
                "raw" => GdbPcMode.Raw,
                _ => throw new ArgumentException($"pc is linear or raw, not '{words[1]}'"),
            };
        }

        // GDB keeps the eip it read: after a change of the mode it has to read it again
        string text = await pc.DescribeAsync(ct);

        return words.Length > 1 ? [text, "registers GDB holds are old: flushregs"] : [text];
    }

    private async ValueTask<IReadOnlyList<string>> MsrAsync(string[] words, CancellationToken ct)
    {
        if (words.Length < 2)
            throw new ArgumentException("msr needs a number");

        uint number = checked((uint)GdbHex.Number(Bare(words[1])));
        if (words.Length > 2)
            await session.Raw.WriteMsrAsync(number, GdbHex.Number(Bare(words[2])), threads.Core, ct);

        ulong value = await session.Raw.ReadMsrAsync(number, threads.Core, ct);

        return [$"core {threads.Core.Core}: MSR {number:X8} = {value:X16}"];
    }

    private static string Bare(string hex) => hex.StartsWith("0x", StringComparison.OrdinalIgnoreCase) ? hex[2..] : hex;
}
