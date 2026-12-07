using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Context;
using OpenHdt.Session.Memory;
using OpenHdt.Session.Memory.Map;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Breakpoints;

/// <summary>
/// The INT3 bytes of the software breakpoints: written before the CPU runs, the original ones put back at every stop
/// where INT3 still is, so a halted CPU shows its own code. Only where the memory map says the CPU reads from DRAM: an
/// INT3 put into the shadow DRAM while the CPU fetches the code from ROM is never hit (K8 DH_E6, 2026-11-27) [H], and a
/// cached write above TOP_MEM hangs the core (BH_E4/E9, 2026-11-29) [H]. Written with the PHYS_TYPE of the map: DRAM
/// write-back is seen by the CPU as code without WBINVD (K8 DH_E6, 2026-11-24) [H]. Memory is one for every core; the
/// linear address and the map go by core 0, and a core stands on a breakpoint by its own CS base + rIP.
/// </summary>
internal sealed class SoftwareBreakpoints(IMemoryService memory, CodeLinearAddress codeAddress, BreakpointTable table)
{
    public const byte Int3 = 0xCC;

    /// <summary>
    /// Writes INT3 over the byte and the byte back: an address the CPU does not read from DRAM is refused before any
    /// access to memory, a byte that does not take INT3 after it.
    /// </summary>
    /// <exception cref="InvalidOperationException">The CPU does not read the address from DRAM, or the byte does not
    /// read back as INT3.</exception>
    public async ValueTask ProbeAsync(ulong address, CancellationToken ct)
    {
        var (physical, physType) = await WhereAsync(address, ct);
        var original = await memory.ReadPhysicalAsync(physType, physical, 1, ct: ct);
        await memory.WritePhysicalAsync(physType, physical, new[] { Int3 }, ct: ct);
        var written = await memory.ReadPhysicalAsync(physType, physical, 1, ct: ct);
        await memory.WritePhysicalAsync(physType, physical, original, ct: ct);
        if (written[0] != Int3)
            throw new InvalidOperationException($"cannot write a software breakpoint at {address:X}: INT3 reads back as {written[0]:X2} (ROM?)");
    }

    /// <summary>INT3 over every software breakpoint, each checked by the map again; a failure takes back the ones written.</summary>
    /// <exception cref="InvalidOperationException">The CPU no longer reads a breakpoint from DRAM: the BIOS changed the
    /// shadow, the CPU left SMM.</exception>
    public async ValueTask InsertAsync(CancellationToken ct)
    {
        try
        {
            foreach (var point in table.Software)
            {
                var (physical, physType) = await WhereAsync(point.Address, ct);
                var original = await memory.ReadPhysicalAsync(physType, physical, 1, ct: ct);
                await memory.WritePhysicalAsync(physType, physical, new[] { Int3 }, ct: ct);
                table.Inserted.Add(new SoftwareInsertion(point, physical, physType, original[0]));
            }
        }
        catch
        {
            await RemoveAsync(ct);

            throw;
        }
    }

    /// <summary>The original bytes back, the last written first.</summary>
    public async ValueTask RemoveAsync(CancellationToken ct)
    {
        for (int i = table.Inserted.Count - 1; i >= 0; i--)
        {
            await PutBackAsync(table.Inserted[i], ct);
            table.Inserted.RemoveAt(i);
        }
    }

    /// <summary>The original byte of one breakpoint back, when it is in memory.</summary>
    public async ValueTask RemoveAsync(Breakpoint point, CancellationToken ct)
    {
        int i = table.Inserted.FindIndex(x => x.Point == point);
        if (i < 0)
            return;

        await PutBackAsync(table.Inserted[i], ct);
        table.Inserted.RemoveAt(i);
    }

    /// <summary>The breakpoint whose INT3 is under CS base + rIP of a core; null when none is.</summary>
    public async ValueTask<Breakpoint?> InsertedAtAsync(int core, CancellationToken ct)
    {
        if (table.Inserted.Count == 0)
            return null;

        ulong linear = await codeAddress.ReadAsync(core, ct);

        return table.Inserted.FirstOrDefault(x => x.Point.Address == linear)?.Point;
    }

    /// <summary>The software breakpoint at CS base + rIP of a core; null when none is.</summary>
    public async ValueTask<Breakpoint?> UnderCpuAsync(int core, CancellationToken ct)
    {
        if (table.Software.Count == 0)
            return null;

        ulong linear = await codeAddress.ReadAsync(core, ct);

        return table.Software.FirstOrDefault(b => b.Address == linear);
    }

    // a byte other than INT3 was written by the program while the CPU ran (the BIOS copied its ROM into shadow DRAM,
    // a loader put its code there): the old byte would overwrite it, so memory keeps what the program wrote
    private async ValueTask PutBackAsync(SoftwareInsertion insertion, CancellationToken ct)
    {
        var now = await memory.ReadPhysicalAsync(insertion.PhysType, insertion.Physical, 1, ct: ct);
        if (now[0] != Int3)
            return;

        await memory.WritePhysicalAsync(insertion.PhysType, insertion.Physical, new[] { insertion.Original }, ct: ct);
    }

    // the physical address of core 0 and the PHYS_TYPE of its map; the CPU must read the address from DRAM
    private async ValueTask<(ulong Physical, HdtPhysType PhysType)> WhereAsync(ulong address, CancellationToken ct)
    {
        ulong physical = (await memory.TranslateAsync(address, ct: ct)).Physical;
        var region = await memory.MapAsync(physical, ct: ct);
        if (region.Destination != HdtMemoryDestination.Dram)
            throw new InvalidOperationException($"cannot write a software breakpoint at {address:X}: the CPU reads physical {physical:X8} from the I/O side ({Why(region.Rule)}); use an execute breakpoint");

        return (physical, region.PhysType);
    }

    private static string Why(MemoryRule rule) => rule switch
    {
        MemoryRule.MtrrOff => "the MTRRs are off, early in POST",
        MemoryRule.Apic => "the page of the local APIC",
        MemoryRule.Aseg => "ASEG outside SMM",
        MemoryRule.Tseg => "TSEG outside SMM",
        MemoryRule.FixedMtrr => "RdDram of its fixed MTRR is clear: ROM",
        MemoryRule.VarDramOff => "SYS_CFG.MtrrVarDramEn is clear",
        MemoryRule.Iorr => "RdMem of its IORR is clear",
        _ => "at or above TOP_MEM: ROM or a device",
    };

}
