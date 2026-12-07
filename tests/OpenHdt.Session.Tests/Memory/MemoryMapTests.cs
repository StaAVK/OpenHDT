using OpenHdt.Bits;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Hdt.Testing.Map;
using OpenHdt.Session.Memory;
using OpenHdt.Session.Memory.Map;

namespace OpenHdt.Session.Tests.Memory;

/// <summary>
/// The memory map by the MSRs of the model: the rules in their order, the PHYS_TYPE of each, the snapshot of the MSRs
/// and an access by the map split at the pages.
/// </summary>
public sealed class MemoryMapTests
{
    private const ulong DefTypeOff = 0;
    private const ulong DefTypeFixedOnWb = 0xC06;
    private const ulong FixDramEn = 1UL << 18;
    private const ulong VarDramEn = 1UL << 20;
    private const ulong Tom2En = 1UL << 21;
    private const ulong Valid = 1UL << 11;
    private const ulong Mask4GiB = 0xFF_0000_0000 | Valid;

    // a byte of a fixed MTRR: RdDram (bit 4), WrDram (bit 3), the type
    private const ulong RdWrWb = 0x1E;
    private const ulong WrOnlyWb = 0x0E;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(0x1000UL)]
    [InlineData(0xF_0000UL)]
    [InlineData(0xFFFF_FFF0UL)]
    public async Task MtrrsOff_EveryAddressGoesToIoUncached(ulong physical)
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[MemoryMapModel.DefType] = DefTypeOff;

        var region = await rig.Session.Memory.MapAsync(physical, ct: Ct);

        Assert.Equal(MemoryRule.MtrrOff, region.Rule);
        Assert.Equal(HdtMemoryDestination.Io, region.Destination);
        Assert.Equal(0x000UL, region.PhysType.Value);
    }

    [Fact]
    public async Task BelowTopMem_DramWriteBack_FromItUp_IoUncached()
    {
        var rig = await SessionRig.OpenAsync();

        var below = await rig.Session.Memory.MapAsync(MemoryMapModel.TopOfMemory - 1, ct: Ct);
        var above = await rig.Session.Memory.MapAsync(MemoryMapModel.TopOfMemory, ct: Ct);

        Assert.Equal((MemoryRule.BelowTopMem, HdtMemoryDestination.Dram, MemoryType.Wb, 0x340UL),
            (below.Rule, below.Destination, below.Type, below.PhysType.Value));
        Assert.Equal((MemoryRule.AboveTopMem, HdtMemoryDestination.Io, 0x000UL), (above.Rule, above.Destination, above.PhysType.Value));
        Assert.Equal((MemoryMapModel.TopOfMemory - 0x1000, MemoryMapModel.TopOfMemory), (below.Start, below.End));
    }

    [Fact]
    public async Task VariableMtrrs_UcWins_WtWithWbIsWt_NoMatchIsTheDefault()
    {
        var rig = await SessionRig.OpenAsync();
        // 0-4 GiB WB; 0-16 MiB also WT; 1-2 MiB also UC; the default UC
        rig.Core.Msr[MemoryMapModel.DefType] = 0x800;
        Variable(rig.Core, 0, 0x0000_0006, Mask4GiB);
        Variable(rig.Core, 1, 0x0000_0004, 0xFF_FF00_0000 | Valid);
        Variable(rig.Core, 2, 0x0010_0000, 0xFF_FFF0_0000 | Valid);

        Assert.Equal(MemoryType.Uc, (await rig.Session.Memory.MapAsync(0x10_0000, ct: Ct)).Type);
        Assert.Equal(MemoryType.Wt, (await rig.Session.Memory.MapAsync(0x20_0000, ct: Ct)).Type);
        Assert.Equal(MemoryType.Wb, (await rig.Session.Memory.MapAsync(0x2000_0000, ct: Ct)).Type);

        var uc = await rig.Session.Memory.MapAsync(0x10_0000, ct: Ct);
        Assert.Equal(0x040UL, uc.PhysType.Value);
        Assert.Equal(0x340UL, (await rig.Session.Memory.MapAsync(0x20_0000, ct: Ct)).PhysType.Value);

        await rig.Session.Registers.WriteMsrAsync("MTRRphysMask0", BitString.AllZeros(64), ct: Ct);
        Assert.Equal(MemoryType.Uc, (await rig.Session.Memory.MapAsync(0x2000_0000, ct: Ct)).Type);
    }

    [Fact]
    public async Task FixedMtrrs_RdDramOfTheByte_DecidesBelowOneMiB()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[MemoryMapModel.DefType] = DefTypeFixedOnWb;
        rig.Core.Msr[MemoryMapModel.SysCfg] = FixDramEn | VarDramEn;
        // C0000-C0FFF read from DRAM, F0000-F0FFF from ROM (RdDram clear), as a BIOS leaves the shadow
        rig.Core.Msr[MemoryMapModel.FixedMtrrs[3]] = RdWrWb;
        rig.Core.Msr[MemoryMapModel.FixedMtrrs[9]] = WrOnlyWb;

        var shadow = await rig.Session.Memory.MapAsync(0xC_0000, ct: Ct);
        var rom = await rig.Session.Memory.MapAsync(0xF_0841, ct: Ct);

        Assert.Equal((MemoryRule.FixedMtrr, HdtMemoryDestination.Dram, MemoryType.Wb, 0x340UL),
            (shadow.Rule, shadow.Destination, shadow.Type, shadow.PhysType.Value));
        Assert.Equal((MemoryRule.FixedMtrr, HdtMemoryDestination.Io, 0x000UL), (rom.Rule, rom.Destination, rom.PhysType.Value));
    }

    [Fact]
    public async Task FixedMtrrs_ReadWithMtrrFixDramModEn_ThenSysCfgPutBack()
    {
        var rig = await SessionRig.OpenAsync();
        const ulong modEn = 1UL << 19;
        ulong sysCfg = FixDramEn | VarDramEn;
        rig.Core.Msr[MemoryMapModel.DefType] = DefTypeFixedOnWb;
        rig.Core.Msr[MemoryMapModel.SysCfg] = sysCfg;
        rig.Core.Msr[MemoryMapModel.FixedMtrrs[3]] = RdWrWb;
        // as the CPU: RdDram and WrDram read as 0 while MtrrFixDramModEn is clear
        rig.Model.MsrRead = n => MemoryMapModel.FixedMtrrs.Contains(n) && (rig.Core.Msr[MemoryMapModel.SysCfg] & modEn) == 0
            ? rig.Core.Msr.GetValueOrDefault(n) & ~0x1818_1818_1818_1818UL
            : null;
        var sysCfgWrites = new List<ulong>();
        rig.Model.MsrWritten = (n, value) =>
        {
            if (n == MemoryMapModel.SysCfg)
                sysCfgWrites.Add(value);
        };

        var region = await rig.Session.Memory.MapAsync(0xC_0000, ct: Ct);
        await rig.Session.Memory.MapAsync(0xC_1000, ct: Ct);

        Assert.Equal(HdtMemoryDestination.Dram, region.Destination);
        Assert.Equal([sysCfg | modEn, sysCfg], sysCfgWrites);
        Assert.Equal(sysCfg, rig.Core.Msr[MemoryMapModel.SysCfg]);
    }

    [Fact]
    public async Task FixedMtrrs_MtrrFixDramModEnAlreadySet_NoWrite()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[MemoryMapModel.DefType] = DefTypeFixedOnWb;
        rig.Core.Msr[MemoryMapModel.SysCfg] = FixDramEn | 1UL << 19 | VarDramEn;
        bool written = false;
        rig.Model.MsrWritten = (_, _) => written = true;

        await rig.Session.Memory.MapAsync(0xC_0000, ct: Ct);

        Assert.False(written);
    }

    [Fact]
    public async Task FixedMtrrs_EachRangeItsByte()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[MemoryMapModel.DefType] = DefTypeFixedOnWb;
        rig.Core.Msr[MemoryMapModel.SysCfg] = FixDramEn | VarDramEn;
        // only one byte of each range reads from DRAM
        rig.Core.Msr[MemoryMapModel.FixedMtrrs[0]] = RdWrWb << 8;
        rig.Core.Msr[MemoryMapModel.FixedMtrrs[2]] = RdWrWb << 16;
        rig.Core.Msr[MemoryMapModel.FixedMtrrs[10]] = RdWrWb << 56;

        Assert.Equal(HdtMemoryDestination.Dram, (await rig.Session.Memory.MapAsync(0x1_0000, ct: Ct)).Destination);
        Assert.Equal(HdtMemoryDestination.Io, (await rig.Session.Memory.MapAsync(0x0_0000, ct: Ct)).Destination);
        Assert.Equal(HdtMemoryDestination.Dram, (await rig.Session.Memory.MapAsync(0xA_8000, ct: Ct)).Destination);
        Assert.Equal(HdtMemoryDestination.Io, (await rig.Session.Memory.MapAsync(0xA_C000, ct: Ct)).Destination);
        Assert.Equal(HdtMemoryDestination.Dram, (await rig.Session.Memory.MapAsync(0xF_FFF0, ct: Ct)).Destination);
        Assert.Equal(HdtMemoryDestination.Io, (await rig.Session.Memory.MapAsync(0xF_E000, ct: Ct)).Destination);
    }

    [Fact]
    public async Task FixedMtrrs_WithoutMtrrFixDramEn_Io()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[MemoryMapModel.DefType] = DefTypeFixedOnWb;
        rig.Core.Msr[MemoryMapModel.FixedMtrrs[3]] = RdWrWb;

        var region = await rig.Session.Memory.MapAsync(0xC_0000, ct: Ct);

        Assert.Equal((MemoryRule.FixedMtrr, HdtMemoryDestination.Io), (region.Rule, region.Destination));
    }

    [Fact]
    public async Task FixedMtrrsOff_BelowOneMiB_GoesByTopMem()
    {
        var rig = await SessionRig.OpenAsync();

        var region = await rig.Session.Memory.MapAsync(0xF_0000, ct: Ct);

        Assert.Equal((MemoryRule.BelowTopMem, HdtMemoryDestination.Dram), (region.Rule, region.Destination));
    }

    [Fact]
    public async Task WithoutMtrrVarDramEn_Io()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[MemoryMapModel.SysCfg] = 0;

        var region = await rig.Session.Memory.MapAsync(0x1000, ct: Ct);

        Assert.Equal((MemoryRule.VarDramOff, HdtMemoryDestination.Io), (region.Rule, region.Destination));
    }

    [Fact]
    public async Task Iorr_ItsRdMemDecides()
    {
        var rig = await SessionRig.OpenAsync();
        // D000_0000.. 1 MiB to I/O (RdMem clear) below TOP_MEM of 4 GiB
        rig.Core.Msr[MemoryMapModel.TopMem] = 0xFF80_0000;
        rig.Core.Msr[MemoryMapModel.IorrBase0] = 0xD000_0000;
        rig.Core.Msr[MemoryMapModel.IorrBase0 + 1] = 0xFF_FFF0_0000 | Valid;

        var device = await rig.Session.Memory.MapAsync(0xD000_1000, ct: Ct);
        var dram = await rig.Session.Memory.MapAsync(0xD010_0000, ct: Ct);

        Assert.Equal((MemoryRule.Iorr, HdtMemoryDestination.Io), (device.Rule, device.Destination));
        Assert.Equal((MemoryRule.BelowTopMem, HdtMemoryDestination.Dram), (dram.Rule, dram.Destination));
    }

    [Fact]
    public async Task TopMem2_AboveFourGiB_OnlyWithMtrrTom2En()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[MemoryMapModel.TopMem2] = 0x1_8000_0000;

        Assert.Equal(MemoryRule.AboveTopMem, (await rig.Session.Memory.MapAsync(0x1_0000_0000, ct: Ct)).Rule);

        await rig.Session.Registers.WriteMsrAsync("SYS_CFG", BitString.FromUInt128(VarDramEn | Tom2En, 64), ct: Ct);

        Assert.Equal(MemoryRule.BelowTopMem2, (await rig.Session.Memory.MapAsync(0x1_0000_0000, ct: Ct)).Rule);
        Assert.Equal(MemoryRule.AboveTopMem, (await rig.Session.Memory.MapAsync(0x1_8000_0000, ct: Ct)).Rule);
    }

    [Fact]
    public async Task ApicPage_IoUncached_WhenTheApicIsOn()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[MemoryMapModel.TopMem] = 0xFF80_0000;
        rig.Core.Msr[MemoryMapModel.ApicBase] = 0xFEE0_0000 | (1 << 11);

        var region = await rig.Session.Memory.MapAsync(0xFEE0_0300, ct: Ct);

        Assert.Equal((MemoryRule.Apic, HdtMemoryDestination.Io, 0x000UL), (region.Rule, region.Destination, region.PhysType.Value));
        Assert.Equal(MemoryRule.BelowTopMem, (await rig.Session.Memory.MapAsync(0xFEE0_1000, ct: Ct)).Rule);
    }

    [Fact]
    public async Task Aseg_DramInSmm_IoOutside()
    {
        var rig = await SessionRig.OpenAsync();
        // ASEG valid, its DRAM type WB
        rig.Core.Msr[MemoryMapModel.SmmMask] = 1 | 6 << 8;

        var outside = await rig.Session.Memory.MapAsync(0xA_8000, ct: Ct);
        Assert.Equal((MemoryRule.Aseg, HdtMemoryDestination.Io), (outside.Rule, outside.Destination));

        rig.Core.Msr[SessionRig.DebugStatus] = 1 << 2;
        await rig.Session.Run.StepAsync(ct: Ct);

        var inside = await rig.Session.Memory.MapAsync(0xA_8000, ct: Ct);
        Assert.Equal((MemoryRule.Aseg, HdtMemoryDestination.Dram, MemoryType.Wb, 0x340UL),
            (inside.Rule, inside.Destination, inside.Type, inside.PhysType.Value));
    }

    [Fact]
    public async Task Tseg_ByItsBaseAndMask()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[SessionRig.DebugStatus] = 1 << 2;
        // TSEG 3FF0_0000.. 1 MiB, valid, its DRAM type WB
        rig.Core.Msr[MemoryMapModel.SmmAddr] = 0x3FF0_0000;
        rig.Core.Msr[MemoryMapModel.SmmMask] = 0xFF_FFF0_0000 | 2 | 6 << 12;

        var tseg = await rig.Session.Memory.MapAsync(0x3FF8_0000, ct: Ct);
        var below = await rig.Session.Memory.MapAsync(0x3FE0_0000, ct: Ct);

        Assert.Equal((MemoryRule.Tseg, HdtMemoryDestination.Dram, MemoryType.Wb), (tseg.Rule, tseg.Destination, tseg.Type));
        Assert.Equal(MemoryRule.BelowTopMem, below.Rule);
    }

    [Fact]
    public async Task TheMsrs_AreReadOncePerStop_AgainAfterAStepOrAnMsrWrite()
    {
        var rig = await SessionRig.OpenAsync();

        await rig.Session.Memory.MapAsync(0x1000, ct: Ct);
        int first = rig.MsrReads().Count();
        await rig.Session.Memory.MapAsync(0x2000, ct: Ct);
        Assert.Equal(first, rig.MsrReads().Count());

        await rig.Session.Run.StepAsync(ct: Ct);
        int stepped = rig.MsrReads().Count();
        await rig.Session.Memory.MapAsync(0x2000, ct: Ct);
        Assert.Equal(stepped + first, rig.MsrReads().Count());

        await rig.Session.Registers.WriteMsrAsync("HDT_CFG", BitString.AllZeros(32), ct: Ct);
        int written = rig.MsrReads().Count();
        await rig.Session.Memory.MapAsync(0x2000, ct: Ct);
        Assert.Equal(written + first, rig.MsrReads().Count());
    }

    [Fact]
    public async Task TheFixedMtrrs_AreReadOnlyForAnAddressBelowOneMiB()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[MemoryMapModel.DefType] = DefTypeFixedOnWb;
        rig.Core.Msr[MemoryMapModel.SysCfg] = FixDramEn | VarDramEn;

        await rig.Session.Memory.MapAsync(0x20_0000, ct: Ct);
        Assert.DoesNotContain(MemoryMapModel.FixedMtrrs[0], rig.MsrReads());
        Assert.Contains(MemoryMapModel.TopMem, rig.MsrReads());

        await rig.Session.Memory.MapAsync(0x1000, ct: Ct);
        Assert.Contains(MemoryMapModel.FixedMtrrs[0], rig.MsrReads());
    }

    [Fact]
    public async Task ReadByTheMap_EveryPageItsPhysType_NeighboursJoined()
    {
        var rig = await SessionRig.OpenAsync();
        ulong top = MemoryMapModel.TopOfMemory;
        byte[] data = [.. Enumerable.Range(0, 0x2010).Select(i => (byte)i)];
        rig.Model.WriteMemory(top - 0x2000, data);
        rig.Core.Srb[SessionRig.PhysType] = 0x340;

        var read = await rig.Session.Memory.ReadPhysicalAsync(top - 0x2000, data.Length, ct: Ct);

        Assert.Equal(data, read);
        // two pages of DRAM in one piece at 0x340 already set, then the I/O side and back
        Assert.Equal([0x000UL, 0x340UL], rig.PhysTypeWrites());
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task WriteByTheMap_LinearToo_TheRomUncached()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.PhysType] = 0x340;

        await rig.Session.Memory.WriteLinearAsync(0xFFFF_FFF0, new byte[] { 1, 2 }, ct: Ct);

        Assert.Equal([0x000UL, 0x340UL], rig.PhysTypeWrites());
        Assert.Equal(0x0201UL, rig.Model.ReadMemory(0xFFFF_FFF0, 2));
    }

    [Fact]
    public async Task AnExplicitPhysType_IsTheCallers_WithoutTheMap()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[MemoryMapModel.DefType] = DefTypeOff;

        await rig.Session.Memory.ReadPhysicalAsync(HdtPhysType.Default, 0x1000, 4, ct: Ct);

        Assert.Empty(rig.MsrReads());
    }

    private static void Variable(FakeHdtCore core, int n, ulong @base, ulong mask)
    {
        core.Msr[MemoryMapModel.VariableBase(n)] = @base;
        core.Msr[MemoryMapModel.VariableBase(n) + 1] = mask;
    }
}
