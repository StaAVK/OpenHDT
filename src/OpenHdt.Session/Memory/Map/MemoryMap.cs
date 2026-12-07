using OpenHdt.Database.Model;
using OpenHdt.Hdt.Frames;
using OpenHdt.Session.Context;
using OpenHdt.Session.Lease;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Memory.Map;

/// <summary>
/// The memory map of one core by its MSRs, read at the first address after a stop and kept in the short state until the
/// CPU runs, steps, is reset or an MSR is written. Each core has its own MTRRs and is in SMM on its own.
/// RdDram and WrDram of the fixed MTRRs read as 0 while SYS_CFG.MtrrFixDramModEn is clear, as the BIOS leaves it: on a
/// BH_E4/E9 every fixed MTRR read 06, 05 or 00 with SYS_CFG 160601 (2026-12-01) [H]. So, as HDT 7 does, the bit is set
/// for the read of the fixed MTRRs and SYS_CFG put back after it; the CPU stands in HDT meanwhile.
/// </summary>
internal sealed class MemoryMap(IRegisterService registers, RegisterSetContent set, ShortState state)
{
    private readonly bool _hasTopMem2 = MemoryMapNames.Require(set);
    private readonly int _inSmmBit = set.Find(RegisterSpace.Msr, ContextNames.DebugStatus).Field(ContextNames.InSmm).Lo;

    /// <param name="core">One core: its MTRRs, its SMM.</param>
    public async ValueTask<MemoryRegion> RegionAsync(CoreSelection core, ulong physical, CancellationToken ct)
    {
        if (!state.MapRegisters.TryGetValue(core.Core, out var map))
        {
            map = new MapRegisters(
                await MsrAsync(MemoryMapNames.DefType, core, ct),
                await MsrAsync(MemoryMapNames.SysCfg, core, ct),
                await MsrAsync(MemoryMapNames.ApicBase, core, ct),
                await MsrAsync(MemoryMapNames.SmmAddr, core, ct),
                await MsrAsync(MemoryMapNames.SmmMask, core, ct),
                (await MsrAsync(ContextNames.DebugStatus, core, ct) >> _inSmmBit & 1) != 0);
            state.MapRegisters[core.Core] = map;
        }

        var needs = MemoryMapRules.Needs(map, physical);
        if (needs.HasFlag(MapGroups.Fixed) && map.Fixed is null)
        {
            map.Fixed = await FixedAsync(core, ct);
            // the writes of SYS_CFG forgot the snapshot
            state.MapRegisters[core.Core] = map;
        }

        if (needs.HasFlag(MapGroups.Upper) && map.Upper is null)
        {
            map.Upper = new UpperRegisters(
                await MsrsAsync(MemoryMapNames.VariableBase, core, ct),
                await MsrsAsync(MemoryMapNames.VariableMask, core, ct),
                await MsrsAsync(MemoryMapNames.IorrBase, core, ct),
                await MsrsAsync(MemoryMapNames.IorrMask, core, ct),
                await MsrAsync(MemoryMapNames.TopMem, core, ct),
                _hasTopMem2 ? await MsrAsync(MemoryMapNames.TopMem2, core, ct) : 0);
        }

        return MemoryMapRules.Decide(map, physical);
    }

    private async ValueTask<ulong[]> FixedAsync(CoreSelection core, CancellationToken ct)
    {
        var sysCfg = await registers.ReadMsrAsync(MemoryMapNames.SysCfg, core, ct);
        if (sysCfg[MemoryMapRules.MtrrFixDramModEn])
            return await MsrsAsync(MemoryMapNames.Fixed, core, ct);

        await registers.WriteMsrAsync(MemoryMapNames.SysCfg, sysCfg.WithBit(MemoryMapRules.MtrrFixDramModEn, true), core, ct);
        try
        {
            return await MsrsAsync(MemoryMapNames.Fixed, core, ct);
        }
        finally
        {
            // put back even after a failure or a cancel: the BIOS keeps the bit clear so that nothing changes the shadow
            await registers.WriteMsrAsync(MemoryMapNames.SysCfg, sysCfg, core, CancellationToken.None);
        }
    }

    private async ValueTask<ulong[]> MsrsAsync(IReadOnlyList<string> names, CoreSelection core, CancellationToken ct)
    {
        var values = new ulong[names.Count];
        for (int i = 0; i < values.Length; i++)
            values[i] = await MsrAsync(names[i], core, ct);

        return values;
    }

    private async ValueTask<ulong> MsrAsync(string name, CoreSelection core, CancellationToken ct) =>
        (await registers.ReadMsrAsync(name, core, ct)).ToUInt64();
}
