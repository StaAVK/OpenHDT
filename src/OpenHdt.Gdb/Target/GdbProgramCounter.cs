using OpenHdt.Bits;
using OpenHdt.Session;

namespace OpenHdt.Gdb.Target;

/// <summary>
/// The <c>eip</c> or <c>rip</c> GDB sees and writes, of the core of the current thread. The session keeps the raw rIP;
/// the linear address is made here only, from one snapshot of CS per core and stop, so that every conversion of a stop
/// uses the same base. With <paramref name="is64"/> (the x86-64 description) the value is 64 bits, and 64-bit code is
/// that of long mode only: EFER.LMA and CS.L, as the CPU itself forms the address.
/// </summary>
internal sealed class GdbProgramCounter(IHdtSession session, GdbThreads threads, int code32Bit, int code64Bit, GdbPcMode mode,
    bool is64 = false)
{
    public const string Ip = "rIP";
    public const string Efer = "EFER";

    /// <summary>EFER.LMA, bit 10 of x86.</summary>
    public const int LongModeActive = 10;
    public const string CsSelector = "CS Sel";
    public const string CsBase = "CS Base";
    public const string CsLimit = "CS Limit";
    public const string CsAttributes = "CS Attr.";

    private readonly Dictionary<int, CsState> _states = [];

    public GdbPcMode Mode { get; set; } = mode;

    /// <summary>The CPU runs, steps or was reset: CS may be another one at the next stop.</summary>
    public void Forget() => _states.Clear();

    public async ValueTask<CsState> StateAsync(CancellationToken ct)
    {
        var core = threads.Core;
        if (_states.TryGetValue(core.Core, out var known))
            return known;

        var attributes = await session.Registers.ReadSrbAsync(CsAttributes, core, ct);
        // the i386 description keeps CS.L alone, as it always did; it shows the low half either way
        bool code64 = attributes[code64Bit] && (!is64 || (await session.Registers.ReadMsrAsync(Efer, core, ct))[LongModeActive]);
        var state = new CsState(
            (ushort)(await session.Registers.ReadSrbAsync(CsSelector, core, ct)).ToUInt64(),
            (await session.Registers.ReadSrbAsync(CsBase, core, ct)).ToUInt64(),
            (await session.Registers.ReadSrbAsync(CsLimit, core, ct)).ToUInt64(),
            attributes[code32Bit],
            code64);
        _states[core.Core] = state;

        return state;
    }

    public async ValueTask<ulong> ReadAsync(CancellationToken ct)
    {
        ulong ip = (await session.Registers.ReadGprAsync(Ip, threads.Core, ct)).ToUInt64();
        ulong width = is64 ? ulong.MaxValue : 0xFFFF_FFFF;
        if (Mode == GdbPcMode.Raw)
            return ip & width;

        var cs = await StateAsync(ct);

        // 64-bit code has no segment base
        return cs.Code64 ? ip & width : (cs.Base + ip) & 0xFFFF_FFFF;
    }

    /// <exception cref="NotSupportedException">The linear address is below the base of CS or beyond its limit: it is
    /// reached only by another CS, and the server writes no selectors. Under x86-64: in 64-bit code an address that is
    /// not canonical (it would fault at the resume), elsewhere one beyond 32 bits.</exception>
    public async ValueTask WriteAsync(ulong value, CancellationToken ct)
    {
        if (is64)
        {
            var state = await StateAsync(ct);
            if (state.Code64)
            {
                if ((long)value >> 47 is not (0 or -1))
                    throw new NotSupportedException($"rip {value:x} is not canonical: bits 63:47 must be equal");

                await WriteIpAsync(value, ulong.MaxValue, ct);

                return;
            }

            if (value > 0xFFFF_FFFF)
                throw new NotSupportedException($"rip {value:x} is beyond 32 bits outside 64-bit code");
        }

        ulong offset = value & 0xFFFF_FFFF;
        if (Mode == GdbPcMode.Linear)
        {
            var cs = await StateAsync(ct);
            if (!cs.Code64)
            {
                if (offset < cs.Base)
                    throw new NotSupportedException($"eip {offset:x} is below the base {cs.Base:x} of CS: another CS is needed");

                offset -= cs.Base;
                // no 16-bit cap: in unreal mode the limit allows more
                if (offset > cs.Limit)
                    throw new NotSupportedException($"eip {value:x} is beyond the limit {cs.Limit:x} of CS");
            }
        }

        await WriteIpAsync(offset, 0xFFFF_FFFF, ct);
    }

    /// <summary>The mode and the raw state, for <c>monitor pc</c>.</summary>
    public async ValueTask<string> DescribeAsync(CancellationToken ct)
    {
        ulong ip = (await session.Registers.ReadGprAsync(Ip, threads.Core, ct)).ToUInt64();
        var cs = await StateAsync(ct);
        string offset = ip > 0xFFFF_FFFF ? $"{ip:X16}" : $"{ip:X8}";

        return $"core {threads.Core.Core}; pc {Mode.ToString().ToLowerInvariant()}; CS:EIP = {cs.Selector:X4}:{offset}; base {cs.Base:X8}, limit {cs.Limit:X8}, " +
            $"D={(cs.Code32 ? 1 : 0)} L={(cs.Code64 ? 1 : 0)}";
    }

    // the bits of rIP beyond the mask stay as they are
    private async ValueTask WriteIpAsync(ulong value, ulong mask, CancellationToken ct)
    {
        var old = await session.Registers.ReadGprAsync(Ip, threads.Core, ct);
        ulong kept = old.ToUInt64() & ~mask;
        await session.Registers.WriteGprAsync(Ip, BitString.FromUInt128(kept | (value & mask), old.Length), threads.Core, ct);
    }
}
