using OpenHdt.Database.Model;
using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Context;
using OpenHdt.Session.Cores;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Breakpoints;

/// <summary>
/// Arms and disarms the debug registers of the cores and keeps the software breakpoints. HDT_CFG.HDT_DBG goes on in a
/// core with its first breakpoint of any kind and back with its last; a software breakpoint is in memory, so on every
/// core: a core without HDT_DBG would give INT3 to the handler of the program. CR4.DE the same for port breakpoints.
/// </summary>
internal sealed class BreakpointService(IRegisterService registers, RegisterSetContent set, BreakpointTable table,
    DebugRegisters debugRegisters, SoftwareBreakpoints software, CoreRoster roster, int linearAddressBits) : IBreakpointService
{
    public IReadOnlyList<Breakpoint> List => [.. table.Set];

    public async ValueTask<Breakpoint> SetAsync(BreakpointKind kind, ulong address, int length = 1, ValueCondition? condition = null,
        CoreSelection? cores = null, CancellationToken ct = default)
    {
        Validate(kind, address, length, condition);
        if (kind == BreakpointKind.Software && cores is not null)
            throw new ArgumentException("a software breakpoint is in memory, on every core: no mask", nameof(cores));

        var mask = await roster.OneOrAllAsync(cores ?? CoreSelection.All, ct);
        if (Find(kind, address) is { } existing)
        {
            if (existing.Cores != mask)
                throw new InvalidOperationException($"{kind} at {address:X} is already set on {existing.Cores}");

            return existing;
        }

        var each = await roster.EachAsync(mask, ct);
        if (kind == BreakpointKind.Software)
        {
            await software.ProbeAsync(address, ct);
            await EnableHdtDebugAsync(each, ct);
            var point = new Breakpoint(null, kind, address, 1, null, CoreSelection.All);
            table.Software.Add(point);

            return point;
        }

        int slot = table.FreeSlot(mask);
        if (slot < 0)
            throw new InvalidOperationException($"no free debug register on {mask}: all four are taken");

        await EnableHdtDebugAsync(each, ct);

        if (kind == BreakpointKind.Io)
        {
            foreach (int core in each)
            {
                if (table.SavedCr4.ContainsKey(core))
                    continue;

                var cr4 = await registers.ReadSrbAsync(ContextNames.Cr4, CoreSelection.Single(core), ct);
                table.SavedCr4[core] = cr4;
                await registers.WriteSrbAsync(ContextNames.Cr4, cr4.WithBit(X86Bits.Cr4De, true), allCopies: true, CoreSelection.Single(core), ct);
            }
        }

        var breakpoint = new Breakpoint(slot, kind, address, length, condition, mask);
        table.Hardware.Add(breakpoint);
        foreach (int core in each)
        {
            await debugRegisters.WriteDr7Async(core, _ => true, ct);
            await debugRegisters.WriteAddressAsync(core, slot, address, ct);
            await debugRegisters.ClearStatusAsync(core, ct);
        }

        return breakpoint;
    }

    public async ValueTask<bool> ClearAsync(BreakpointKind kind, ulong address, CancellationToken ct = default)
    {
        if (Find(kind, address) is not { } breakpoint)
            return false;

        // The table changes only after every register is written: a write refused half way (a running CPU) leaves
        // the breakpoint listed and armed, so clearing it again after a halt puts all back.
        var others = table.Set.Where(b => b != breakpoint).ToArray();
        var restoreCr4 = new List<int>();
        if (breakpoint.Slot is { } slot)
        {
            foreach (int core in await roster.EachAsync(breakpoint.Cores, ct))
            {
                await debugRegisters.WriteDr7Async(core, b => b != breakpoint, ct);
                await debugRegisters.WriteAddressAsync(core, slot, 0, ct);

                if (!others.Any(b => b.Kind == BreakpointKind.Io && b.IsOn(core)) && table.SavedCr4.TryGetValue(core, out var cr4))
                {
                    await registers.WriteSrbAsync(ContextNames.Cr4, cr4, allCopies: true, CoreSelection.Single(core), ct);
                    restoreCr4.Add(core);
                }
            }
        }
        else
        {
            await software.RemoveAsync(breakpoint, ct);
        }

        // a core keeps HDT_DBG while another breakpoint is on it; a software one is on every core
        var restoreHdtConfig = table.SavedHdtConfig.Keys
            .Where(core => !others.Any(b => b.Slot is null || b.IsOn(core)))
            .ToArray();
        foreach (int core in restoreHdtConfig)
            await registers.WriteMsrAsync(ContextNames.HdtConfig, table.SavedHdtConfig[core], CoreSelection.Single(core), ct);

        if (breakpoint.Slot is not null)
            table.Hardware.Remove(breakpoint);
        else
            table.Software.Remove(breakpoint);

        foreach (int core in restoreCr4)
            table.SavedCr4.Remove(core);

        foreach (int core in restoreHdtConfig)
            table.SavedHdtConfig.Remove(core);

        return true;
    }

    public async ValueTask ClearAllAsync(CancellationToken ct = default)
    {
        foreach (var breakpoint in table.Set.ToArray())
            await ClearAsync(breakpoint.Kind, breakpoint.Address, ct);
    }

    private async ValueTask EnableHdtDebugAsync(IReadOnlyList<int> cores, CancellationToken ct)
    {
        int hdtDebug = set.Find(RegisterSpace.Msr, ContextNames.HdtConfig).Field(ContextNames.HdtDebug).Lo;
        foreach (int core in cores)
        {
            if (table.SavedHdtConfig.ContainsKey(core))
                continue;

            var config = await registers.ReadMsrAsync(ContextNames.HdtConfig, CoreSelection.Single(core), ct);
            table.SavedHdtConfig[core] = config;
            await registers.WriteMsrAsync(ContextNames.HdtConfig, config.WithBit(hdtDebug, true), CoreSelection.Single(core), ct);
        }
    }

    private Breakpoint? Find(BreakpointKind kind, ulong address) =>
        table.Set.FirstOrDefault(b => b.Kind == kind && b.Address == address);

    private void Validate(BreakpointKind kind, ulong address, int length, ValueCondition? condition)
    {
        // by the generation, not by the mode of the cores: a breakpoint set before the program enters long mode is
        // still taken, and one of long mode that the CPU left does not fire
        if (kind != BreakpointKind.Io && !Reaches(address))
            throw new ArgumentOutOfRangeException(nameof(address), linearAddressBits == 32
                ? $"{address:X} is beyond the 32 bits of a linear address of this CPU"
                : $"{address:X16} is not canonical: bits 63:{linearAddressBits - 1} must be equal");

        if (kind is BreakpointKind.Execute or BreakpointKind.Software ? length != 1 : length is not (1 or 2 or 4))
            throw new ArgumentOutOfRangeException(nameof(length), $"{kind}: a length of {length} does not fit a debug register");

        if (address % (ulong)length != 0)
            throw new ArgumentOutOfRangeException(nameof(address), $"{address:X} is not aligned to {length} bytes");

        if (kind == BreakpointKind.Io && address > ushort.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(address), $"port {address:X} is above FFFF");

        if (condition is not null && kind is not (BreakpointKind.Write or BreakpointKind.Access))
            throw new ArgumentException($"{kind}: only a write or an access has a condition on the value", nameof(condition));
    }

    // 32 bits: no bit above them; long mode: bits 63:47 all equal
    private bool Reaches(ulong address) => linearAddressBits == 32
        ? address <= uint.MaxValue
        : (long)address >> (linearAddressBits - 1) is 0 or -1;
}
