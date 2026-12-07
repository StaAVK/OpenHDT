using OpenHdt.Gdb.Registers;
using OpenHdt.Gdb.Target;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Breakpoints;

namespace OpenHdt.Gdb.Tests.Target;

/// <summary>The x86-64 description on a modelled K8: 64-bit registers, rip by the mode of the code, kernel addresses.</summary>
public sealed class X64Tests
{
    private const ulong KernelEntry = 0xFFFF_FFFF_B240_0083;
    private const int Rip = 16;
    private const int FsBase = 40;
    private const int GsBase = 41;

    [Fact]
    public void TargetXml_Amd64_TheCoreTheBasesAndCs()
    {
        string xml = GdbRegisters.X64.Xml;

        Assert.Contains("<architecture>i386:x86-64</architecture>", xml, StringComparison.Ordinal);
        Assert.Contains("<feature name=\"org.gnu.gdb.i386.segments\">", xml, StringComparison.Ordinal);
        Assert.Contains("<reg name=\"rip\" bitsize=\"64\" type=\"code_ptr\" regnum=\"16\"", xml, StringComparison.Ordinal);
        Assert.Contains("<reg name=\"r15\" bitsize=\"64\"", xml, StringComparison.Ordinal);
        Assert.Contains("<reg name=\"eflags\" bitsize=\"32\"", xml, StringComparison.Ordinal);
        Assert.Contains($"<reg name=\"fs_base\" bitsize=\"64\" type=\"int64\" regnum=\"{FsBase}\"", xml, StringComparison.Ordinal);
        Assert.Contains("<feature name=\"org.openhdt.x86.segments\">", xml, StringComparison.Ordinal);
        Assert.DoesNotContain("xmm", xml, StringComparison.Ordinal);
        Assert.Equal(3, xml.Split("</feature>").Length - 1);
    }

    [Fact]
    public async Task G_64BitGprsAndRip_InTheOrderOfAmd64()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);
        rig.LongMode(KernelEntry);
        rig.Core.Gpr[0] = 0x1122_3344_5566_7788;
        rig.Core.Gpr[3] = 0xAAAA_BBBB_CCCC_DDDD;
        rig.Core.Gpr[GdbRig.R8 + 7] = 0xFFFF_8A54_4000_0000;

        string g = await rig.AskAsync("g");

        Assert.Equal(GdbHex.Register(0x1122_3344_5566_7788, 8), g[..16]);
        Assert.Equal(GdbHex.Register(0xAAAA_BBBB_CCCC_DDDD, 8), g.Substring(16, 16));
        Assert.Equal(GdbHex.Register(0xFFFF_8A54_4000_0000, 8), g.Substring(15 * 16, 16));
        Assert.Equal(GdbHex.Register(KernelEntry, 8), g.Substring(Rip * 16, 16));
        Assert.Equal(rig.Registers!.All.Sum(r => r.Bytes) * 2, g.Length);
    }

    [Fact]
    public async Task P_AGpr_AllOf64Bits()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);

        Assert.Equal("OK", await rig.AskAsync($"P8={GdbHex.Register(0x0123_4567_89AB_CDEF, 8)}"));

        Assert.Equal(0x0123_4567_89AB_CDEFUL, rig.Core.Gpr[GdbRig.R8]);
    }

    [Fact]
    public async Task Rip_In64BitCode_WithoutTheBaseOfCs()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);
        rig.LongMode(KernelEntry, csBase: 0x1000);

        Assert.Equal(GdbHex.Register(KernelEntry, 8), await rig.AskAsync($"p{Rip:x}"));
    }

    // CS.L means nothing without EFER.LMA, and compatibility mode is 32-bit code: both add the base, modulo 4 GiB
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task Rip_Outside64BitCode_WithTheBaseOfCs(bool longMode, bool csL)
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);
        rig.LongMode(0xF000_0000, csBase: 0x2000_0000);
        rig.Core.Msr[GdbRig.Efer] = longMode ? 1UL << 10 : 0;
        rig.Core.Srb[GdbRig.CsAttributes] = csL ? 1UL << 9 : 1UL << 10;

        Assert.Equal(GdbHex.Register(0x1000_0000, 8), await rig.AskAsync($"p{Rip:x}"));
    }

    [Fact]
    public async Task Raw_RipAsItIs()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(GdbPcMode.Raw, GdbArchitecture.X64);
        rig.LongMode(KernelEntry);

        Assert.Equal(GdbHex.Register(KernelEntry, 8), await rig.AskAsync($"p{Rip:x}"));
    }

    [Fact]
    public async Task WriteRip_In64BitCode_Canonical_OthersRefused()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);
        rig.LongMode(KernelEntry);

        Assert.Equal("OK", await rig.AskAsync($"P{Rip:x}={GdbHex.Register(0xFFFF_FFFF_B1B6_1C74, 8)}"));
        Assert.Equal(0xFFFF_FFFF_B1B6_1C74UL, rig.Core.Gpr[FakeHdtCore.Rip]);

        Assert.Equal("E01", await rig.AskAsync($"P{Rip:x}={GdbHex.Register(0x0000_8000_0000_0000, 8)}"));
        Assert.Equal(0xFFFF_FFFF_B1B6_1C74UL, rig.Core.Gpr[FakeHdtCore.Rip]);
    }

    [Fact]
    public async Task WriteRip_In32BitCode_BeyondFourGiB_IsRefused()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);
        rig.Core.Gpr[FakeHdtCore.Rip] = 0x1000;

        Assert.Equal("E01", await rig.AskAsync($"P{Rip:x}={GdbHex.Register(0x1_0000_1000, 8)}"));
        Assert.Equal("OK", await rig.AskAsync($"P{Rip:x}={GdbHex.Register(0x2000, 8)}"));
        Assert.Equal(0x2000UL, rig.Core.Gpr[FakeHdtCore.Rip]);
    }

    [Fact]
    public async Task FsAndGsBase_Read_AWriteOfAnotherValueRefused()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);
        rig.Core.Srb[GdbRig.FsBase] = 0x7F12_3456_7000;
        rig.Core.Srb[GdbRig.GsBase] = 0xFFFF_8A57_BFC0_0000;

        Assert.Equal(GdbHex.Register(0x7F12_3456_7000, 8), await rig.AskAsync($"p{FsBase:x}"));
        Assert.Equal(GdbHex.Register(0xFFFF_8A57_BFC0_0000, 8), await rig.AskAsync($"p{GsBase:x}"));

        Assert.Equal("E01", await rig.AskAsync($"P{GsBase:x}={GdbHex.Register(0x1000, 8)}"));
        Assert.Equal("OK", await rig.AskAsync($"P{GsBase:x}={GdbHex.Register(0xFFFF_8A57_BFC0_0000, 8)}"));
        Assert.Equal(0xFFFF_8A57_BFC0_0000UL, rig.Core.Srb[GdbRig.GsBase]);
    }

    [Fact]
    public async Task Z1_AKernelAddress_IsSetAsItIs()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);

        Assert.Equal("OK", await rig.AskAsync($"Z1,{KernelEntry:x},1"));

        Assert.Contains(rig.Session!.Breakpoints.List, b => b.Kind == BreakpointKind.Execute && b.Address == KernelEntry);
    }

    [Fact]
    public async Task Z1_AKernelAddress_UnderI386_IsRefused()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync();

        Assert.Equal("E02", await rig.AskAsync($"Z1,{KernelEntry:x},1"));
    }

    [Fact]
    public async Task Z2_OfEightBytes_TwoOfFour_ZClearsBoth()
    {
        const ulong stack = 0xFFFF_D11E_C16F_BB38;
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);

        Assert.Equal("OK", await rig.AskAsync($"Z2,{stack:x},8"));

        var watches = rig.Session!.Breakpoints.List.Select(b => (b.Kind, b.Address, b.Length)).ToArray();
        Assert.Equal([(BreakpointKind.Write, stack, 4), (BreakpointKind.Write, stack + 4, 4)], watches);

        Assert.Equal("OK", await rig.AskAsync($"z2,{stack:x},8"));
        Assert.Empty(rig.Session.Breakpoints.List);
    }

    [Fact]
    public async Task Z2_OfEightBytes_NotAligned_IsRefused()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);

        Assert.Equal("E01", await rig.AskAsync("Z2,1004,8"));
        Assert.Empty(rig.Session!.Breakpoints.List);
    }

    [Fact]
    public async Task Z4_OfEightBytes_WithOneSlotLeft_LeavesNothingBehind()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);
        foreach (string address in (string[])["3000", "3100", "3200"])
            Assert.Equal("OK", await rig.AskAsync($"Z1,{address},1"));

        Assert.StartsWith("E", await rig.AskAsync("Z4,2000,8"), StringComparison.Ordinal);

        Assert.DoesNotContain(rig.Session!.Breakpoints.List, b => b.Kind == BreakpointKind.Access);
        Assert.Equal(3, rig.Session.Breakpoints.List.Count);
    }

    [Fact]
    public async Task MonitorArch_TheDescriptionAndTheMode_AdviceWhenTheyDiffer()
    {
        await using var rig = new GdbRig(cores: 2);
        await rig.OpenTargetAsync(architecture: GdbArchitecture.X64);
        rig.LongMode(KernelEntry);

        var inLongMode = await MonitorAsync(rig, "arch");
        Assert.Equal(["arch x86-64; core 0 now: long mode, 64-bit code"], inLongMode);

        rig.Core.Msr[GdbRig.Efer] = 0;
        rig.Core.Srb[GdbRig.CsAttributes] = 0;
        var inRealMode = await MonitorAsync(rig, "arch");
        Assert.Equal("arch x86-64; core 0 now: real mode, 16-bit code", inRealMode[0]);
        Assert.Contains("'kill'", inRealMode[1], StringComparison.Ordinal);
    }

    private static async Task<string[]> MonitorAsync(GdbRig rig, string command)
    {
        var replies = (await rig.SendAsync("qRcmd," + GdbHex.Of(command))).Replies;
        Assert.Equal("OK", replies[^1]);

        return [.. replies.SkipLast(1).Select(r => System.Text.Encoding.Latin1.GetString(GdbHex.Bytes(r[1..])).TrimEnd('\n'))];
    }
}
