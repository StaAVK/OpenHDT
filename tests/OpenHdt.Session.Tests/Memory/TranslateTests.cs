using OpenHdt.Hdt.Operations;
using OpenHdt.Hdt.Testing.Map;
using OpenHdt.Session.Memory;
using OpenHdt.Session.Memory.Map;

namespace OpenHdt.Session.Tests.Memory;

/// <summary>The walk of the page tables: tables in the memory of the model, CR0, CR3, CR4 in its SRBs.</summary>
public sealed class TranslateTests
{
    private const ulong Pe = 1;
    private const ulong Pg = 1UL << 31;
    private const ulong Pse = 1 << 4;
    private const ulong Pae = 1 << 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task WithoutPaging_LinearIsPhysical()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.Cr0] = Pe;

        Assert.Equal(new PageTranslation(0x0012_3456, 1UL << 32), await rig.Session.Memory.TranslateAsync(0x0012_3456, ct: Ct));
    }

    // linear 0x00403123: PDE 1, PTE 3, offset 0x123; the directory at 0x10000, the table at 0x11000
    [Fact]
    public async Task Legacy_4KiB()
    {
        var rig = await SessionRig.OpenAsync();
        Paging(rig, 0x10000, 0);
        Dword(rig, 0x10000 + 1 * 4, 0x11000 | 1);
        Dword(rig, 0x11000 + 3 * 4, 0x0055_5000 | 1);

        Assert.Equal(new PageTranslation(0x0055_5123, 0x1000), await rig.Session.Memory.TranslateAsync(0x0040_3123, ct: Ct));
    }

    [Fact]
    public async Task Pse_4MiB()
    {
        var rig = await SessionRig.OpenAsync();
        Paging(rig, 0x10000, Pse);
        Dword(rig, 0x10000 + 1 * 4, 0x0800_0000 | 0x80 | 1);

        Assert.Equal(new PageTranslation(0x0800_3123, 0x40_0000), await rig.Session.Memory.TranslateAsync(0x0040_3123, ct: Ct));
    }

    // without CR4.PSE the PS bit of a PDE is not looked at: the PDE points to a table
    [Fact]
    public async Task PsWithoutPse_IsATable()
    {
        var rig = await SessionRig.OpenAsync();
        Paging(rig, 0x10000, 0);
        Dword(rig, 0x10000 + 1 * 4, 0x11000 | 0x80 | 1);
        Dword(rig, 0x11000 + 3 * 4, 0x0055_5000 | 1);

        Assert.Equal(0x0055_5123UL, (await rig.Session.Memory.TranslateAsync(0x0040_3123, ct: Ct)).Physical);
    }

    [Theory]
    [InlineData(false, "PDE")]
    [InlineData(true, "PTE")]
    public async Task Legacy_NotPresent_SaysWhere(bool pdePresent, string level)
    {
        var rig = await SessionRig.OpenAsync();
        Paging(rig, 0x10000, 0);
        Dword(rig, 0x10000 + 1 * 4, pdePresent ? 0x11000 | 1u : 0);

        var error = await Assert.ThrowsAsync<PageNotPresentException>(
            async () => await rig.Session.Memory.TranslateAsync(0x0040_3123, ct: Ct));

        Assert.Equal(level, error.Level);
        Assert.Equal(0x0040_3123u, error.Linear);
    }

    // linear 0x40603123: PDPTE 1, PDE 3, PTE 3; the PDPT at 0x10000, the directory at 0x11000, the table at 0x12000
    [Fact]
    public async Task Pae_4KiB()
    {
        var rig = await SessionRig.OpenAsync();
        Paging(rig, 0x10000, Pae);
        Qword(rig, 0x10000 + 1 * 8, 0x11000 | 1);
        Qword(rig, 0x11000 + 3 * 8, 0x12000 | 1);
        Qword(rig, 0x12000 + 3 * 8, 0x0077_7000 | 1);

        Assert.Equal(new PageTranslation(0x0077_7123, 0x1000), await rig.Session.Memory.TranslateAsync(0x4060_3123, ct: Ct));
    }

    [Fact]
    public async Task Pae_2MiB()
    {
        var rig = await SessionRig.OpenAsync();
        Paging(rig, 0x10000, Pae);
        Qword(rig, 0x10000 + 1 * 8, 0x11000 | 1);
        Qword(rig, 0x11000 + 3 * 8, 0x0A00_0000 | 0x80 | 1);

        Assert.Equal(new PageTranslation(0x0A00_3123, 0x20_0000), await rig.Session.Memory.TranslateAsync(0x4060_3123, ct: Ct));
    }

    [Fact]
    public async Task Pae_PdpteNotPresent()
    {
        var rig = await SessionRig.OpenAsync();
        Paging(rig, 0x10000, Pae);

        var error = await Assert.ThrowsAsync<PageNotPresentException>(
            async () => await rig.Session.Memory.TranslateAsync(0x4060_3123, ct: Ct));

        Assert.Equal("PDPTE", error.Level);
    }

    [Fact]
    public async Task Pae_AboveFourGiB_IsNotSupported()
    {
        var rig = await SessionRig.OpenAsync();
        Paging(rig, 0x10000, Pae);
        Qword(rig, 0x10000 + 1 * 8, 0x11000 | 1);
        Qword(rig, 0x11000 + 3 * 8, 0x1_0000_0000 | 0x80 | 1);

        await Assert.ThrowsAsync<NotSupportedException>(async () => await rig.Session.Memory.TranslateAsync(0x4060_3123, ct: Ct));
    }

    [Fact]
    public async Task K8_Pae_APageAboveFourGiB_IsTranslated_AndReadByTheMap()
    {
        var rig = await K8Async();
        Paging(rig, 0x10000, Pae);
        Qword(rig, 0x10000 + 1 * 8, 0x11000 | 1);
        Qword(rig, 0x11000 + 3 * 8, 0x12000 | 1);
        Qword(rig, 0x12000 + 3 * 8, 0x1_2345_6000 | 1);
        // DRAM moved above 4 GiB up to TOP_MEM2, as a BIOS does with 4 GiB of memory
        rig.Core.Msr[MemoryMapModel.SysCfg] = MemoryMapModel.SysCfgVarDram | 1UL << 21;
        rig.Core.Msr[MemoryMapModel.TopMem2] = 0x2_0000_0000;
        rig.Model.WriteMemory(0x1_2345_6123, [0x90, 0xCC]);
        rig.Core.Srb[SessionRig.PhysType] = 0x340;

        Assert.Equal(new PageTranslation(0x1_2345_6123, 0x1000), await rig.Session.Memory.TranslateAsync(0x4060_3123, ct: Ct));
        Assert.Equal(new byte[] { 0x90, 0xCC }, await rig.Session.Memory.ReadLinearAsync(0x4060_3123, 2, ct: Ct));
        Assert.Equal(MemoryRule.BelowTopMem2, (await rig.Session.Memory.MapAsync(0x1_2345_6123, ct: Ct)).Rule);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task K8_Pae_ATableAboveFourGiB_IsWalked()
    {
        var rig = await K8Async();
        Paging(rig, 0x10000, Pae);
        Qword(rig, 0x10000 + 1 * 8, 0x11000 | 1);
        Qword(rig, 0x11000 + 3 * 8, 0x1_0000_0000 | 1);
        Qword(rig, 0x1_0000_0000 + 3 * 8, 0x0077_7000 | 1);

        Assert.Equal(new PageTranslation(0x0077_7123, 0x1000), await rig.Session.Memory.TranslateAsync(0x4060_3123, ct: Ct));
    }

    // bits 39:36 of an entry of PAE are address on K8, not dropped as by the mask of K7
    [Fact]
    public async Task K8_Pae_AddressBits39To36_AreKept()
    {
        var rig = await K8Async();
        Paging(rig, 0x10000, Pae);
        Qword(rig, 0x10000 + 1 * 8, 0x11000 | 1);
        Qword(rig, 0x11000 + 3 * 8, 0xF0_0000_0000 | 0x80 | 1);

        Assert.Equal(new PageTranslation(0xF0_0000_3123, 0x20_0000), await rig.Session.Memory.TranslateAsync(0x4060_3123, ct: Ct));
    }

    [Fact]
    public async Task K8_LongMode_APageBeyond40Bits_IsNotSupported()
    {
        var rig = await K8Async();
        LongModePaging(rig, 0x10000);
        Qword(rig, 0x10000 + 1 * 8, 0x11000 | 1);
        Qword(rig, 0x11000 + 2 * 8, 0x12000 | 1);
        Qword(rig, 0x12000 + 3 * 8, 0x13000 | 1);
        Qword(rig, 0x13000 + 4 * 8, 0x100_0000_0000 | 1);

        var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await rig.Session.Memory.TranslateAsync(LongLinear, ct: Ct));

        Assert.Contains("40 address bits", error.Message, StringComparison.Ordinal);
    }

    // linear 0x0000_0080_8060_4123: PML4E 1, PDPTE 2, PDE 3, PTE 4, offset 0x123; tables at 0x10000, 0x11000, 0x12000, 0x13000
    private const ulong LongLinear = 0x0000_0080_8060_4123;

    [Fact]
    public async Task LongMode_4KiB_AndNxIsNoAddress()
    {
        var rig = await LongModeAsync(pde: 0x13000 | 1);
        Qword(rig, 0x13000 + 4 * 8, 1UL << 63 | 0x0055_5000 | 1);

        Assert.Equal(new PageTranslation(0x0055_5123, 0x1000), await rig.Session.Memory.TranslateAsync(LongLinear, ct: Ct));
    }

    [Fact]
    public async Task LongMode_2MiB()
    {
        var rig = await LongModeAsync(pde: 0x0060_0000 | 0x80 | 1);

        Assert.Equal(new PageTranslation(0x0060_4123, 0x20_0000), await rig.Session.Memory.TranslateAsync(LongLinear, ct: Ct));
    }

    [Fact]
    public async Task LongMode_AHighCanonicalAddress_IsWalked()
    {
        // 0xFFFF_8000_0000_1123: PML4E 256, PDPTE 0, PDE 0, PTE 1
        var rig = await SessionRig.OpenAsync();
        LongModePaging(rig, 0x10000);
        Qword(rig, 0x10000 + 256 * 8, 0x11000 | 1);
        Qword(rig, 0x11000, 0x12000 | 1);
        Qword(rig, 0x12000, 0x13000 | 1);
        Qword(rig, 0x13000 + 1 * 8, 0x0077_7000 | 1);
        rig.Model.WriteMemory(0x0077_7123, [0xDE, 0xAD]);

        Assert.Equal(0x0077_7123UL, (await rig.Session.Memory.TranslateAsync(0xFFFF_8000_0000_1123, ct: Ct)).Physical);
        Assert.Equal([0xDE, 0xAD], await rig.Session.Memory.ReadLinearAsync(HdtPhysType.Default, 0xFFFF_8000_0000_1123, 2, ct: Ct));
    }

    [Theory]
    [InlineData(0x0000_8000_0000_0000UL, 1)]   // the first byte is in the hole
    [InlineData(0x0000_7FFF_FFFF_FFFFUL, 2)]   // the last byte is in the hole
    public async Task LongMode_ANonCanonicalRange_IsRefused(ulong linear, int length)
    {
        var rig = await SessionRig.OpenAsync();
        LongModePaging(rig, 0x10000);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await rig.Session.Memory.ReadLinearAsync(HdtPhysType.Default, linear, length, ct: Ct));
    }

    [Fact]
    public async Task LongMode_APageOf1GiB_IsNotSupported()
    {
        var rig = await SessionRig.OpenAsync();
        LongModePaging(rig, 0x10000);
        Qword(rig, 0x10000 + 1 * 8, 0x11000 | 1);
        Qword(rig, 0x11000 + 2 * 8, 0x4000_0000 | 0x80 | 1);

        await Assert.ThrowsAsync<NotSupportedException>(async () => await rig.Session.Memory.TranslateAsync(LongLinear, ct: Ct));
    }

    [Fact]
    public async Task LongMode_AMissingPml4e_NamesItsLevel()
    {
        var rig = await SessionRig.OpenAsync();
        LongModePaging(rig, 0x10000);

        var error = await Assert.ThrowsAsync<PageNotPresentException>(async () => await rig.Session.Memory.TranslateAsync(LongLinear, ct: Ct));

        Assert.Equal(("PML4E", LongLinear), (error.Level, error.Linear));
    }

    [Fact]
    public async Task OutsideLongMode_AnAddressAbove32Bits_IsRefused()
    {
        var rig = await SessionRig.OpenAsync();
        Paging(rig, 0x10000, Pae);

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await rig.Session.Memory.TranslateAsync(LongLinear, ct: Ct));
    }

    private static Task<SessionRig> K8Async() => SessionRig.OpenAsync(SessionRig.K8Set(), family: 8, frame: 78);

    /// <summary>Long mode with the tables of <see cref="LongLinear"/> down to the PDE given.</summary>
    private static async Task<SessionRig> LongModeAsync(ulong pde)
    {
        var rig = await SessionRig.OpenAsync();
        LongModePaging(rig, 0x10000);
        Qword(rig, 0x10000 + 1 * 8, 0x11000 | 1);
        Qword(rig, 0x11000 + 2 * 8, 0x12000 | 1);
        Qword(rig, 0x12000 + 3 * 8, pde);

        return rig;
    }

    private static void LongModePaging(SessionRig rig, ulong cr3)
    {
        Paging(rig, cr3, Pae);
        rig.Core.Msr[SessionRig.Efer] = 1UL << 10;
    }

    private static void Dword(SessionRig rig, ulong address, uint value) =>
        rig.Model.WriteMemory(address, BitConverter.GetBytes(value));

    private static void Qword(SessionRig rig, ulong address, ulong value) =>
        rig.Model.WriteMemory(address, BitConverter.GetBytes(value));

    private static void Paging(SessionRig rig, ulong cr3, ulong cr4)
    {
        rig.Core.Srb[SessionRig.Cr0] = Pe | Pg;
        rig.Core.Srb[SessionRig.Cr3] = cr3;
        rig.Core.Srb[SessionRig.Cr4] = cr4;
    }
}
