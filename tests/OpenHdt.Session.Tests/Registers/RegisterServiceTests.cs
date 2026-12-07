using OpenHdt.Bits;
using OpenHdt.Database.Model;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Registers;

namespace OpenHdt.Session.Tests.Registers;

/// <summary>Registers by name, one kind per method, over the CPU model of K7.</summary>
public sealed class RegisterServiceTests
{
    private const byte MiscCommand = 0xF;
    private const byte ReadGprCommand = 0x2;
    private const byte WriteGprCommand = 0x3;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ANameOfAnotherKindIsNotFound()
    {
        var rig = await RegisterRig.OpenAsync();

        await Assert.ThrowsAsync<KeyNotFoundException>(async () => await rig.Registers.ReadSrbAsync("EAX", ct: Ct));
    }

    [Fact]
    public async Task ANarrowerValueGetsZerosAbove_AWiderOneIsRefused()
    {
        var rig = await RegisterRig.OpenAsync();
        rig.Core.Gpr[0x00] = 0xFFFF_FFFF;

        await rig.Registers.WriteGprAsync("EAX", Bits(0xBEEF, 16), ct: Ct);

        Assert.Equal(0xBEEFUL, rig.Core.Gpr[0x00]);
        await Assert.ThrowsAsync<ArgumentException>(async () => await rig.Registers.WriteGprAsync("EAX", Bits(1, 33), ct: Ct));
        Assert.Equal(0xBEEFUL, rig.Core.Gpr[0x00]);
    }

    [Fact]
    public async Task RegistersAreReadByTheirKindAndNumber()
    {
        var rig = await RegisterRig.OpenAsync();
        rig.Core.Gpr[0x00] = 0x1234_5678;
        rig.Core.Gpr[0x23] = 0x037F;
        rig.Core.Srb[0x111] = 0x0006_0600;
        rig.Core.Msr[0xC001_0010] = 0x0000_0001_001C_0600;

        Assert.Equal(Bits(0x1234_5678, 32), await rig.Registers.ReadGprAsync("EAX", ct: Ct));
        Assert.Equal(Bits(0x037F, 16), await rig.Registers.ReadGprAsync("FPU CW", ct: Ct));
        Assert.Equal(Bits(0x0006_0600, 32), await rig.Registers.ReadSrbAsync("SYS_CFG", ct: Ct));
        Assert.Equal(Bits(0x0000_0001_001C_0600, 64), await rig.Registers.ReadMsrAsync("SYS_CFG", ct: Ct));

        await rig.Registers.WriteGprAsync("EAX", Bits(0xCAFE, 32), ct: Ct);
        await rig.Registers.WriteMsrAsync("SYS_CFG", Bits(0x0000_0002_0000_0001, 64), ct: Ct);

        Assert.Equal(0xCAFEUL, rig.Core.Gpr[0x00]);
        Assert.Equal(0x0000_0002_0000_0001UL, rig.Core.Msr[0xC001_0010]);
        Assert.Empty(rig.Model.Violations);
    }

    // the high half would go through GPR 0x0A: once a write to it left a K7 out of HDT
    [Fact]
    public async Task A64BitGprIsNotWritten()
    {
        var rig = await RegisterRig.OpenAsync();

        await Assert.ThrowsAsync<NotSupportedException>(async () => await rig.Registers.WriteGprAsync("XMM0_LO", Bits(1, 64), ct: Ct));

        Assert.DoesNotContain(rig.Model.Commands, c => c.Code == WriteGprCommand);
    }

    [Fact]
    public async Task A64BitGprIsNotRead_AsHdt7DoesNotReadItsHighHalf()
    {
        var rig = await RegisterRig.OpenAsync();

        await Assert.ThrowsAsync<NotSupportedException>(async () => await rig.Registers.ReadGprAsync("XMM0_LO", ct: Ct));

        // GPR 0x0A is never read: HDT 7 does not
        Assert.DoesNotContain(rig.Model.Commands, c => c.Code == ReadGprCommand && c.Value == 0x0A);
    }

    [Fact]
    public async Task A64BitSrbIsAPairFromEmemOn()
    {
        var rig = await RegisterRig.OpenAsync();
        rig.Core.Srb[0x350] = 0x5566_7788;
        rig.Core.Srb[0x354] = 0x1122_3344;

        Assert.Equal(Bits(0x1122_3344_5566_7788, 64), await rig.Registers.ReadSrbAsync("Emem WIDE", ct: Ct));

        await rig.Registers.WriteSrbAsync("Emem WIDE", Bits(0xAAAA_BBBB_CCCC_DDDD, 64), ct: Ct);

        Assert.Equal(0xCCCC_DDDDUL, rig.Core.Srb[0x350]);
        Assert.Equal(0xAAAA_BBBBUL, rig.Core.Srb[0x354]);
        await Assert.ThrowsAsync<NotSupportedException>(async () => await rig.Registers.ReadSrbAsync("BU_MCA_CTL", ct: Ct));
        await Assert.ThrowsAsync<NotSupportedException>(async () => await rig.Registers.WriteSrbAsync("BU_MCA_CTL", Bits(1, 64), ct: Ct));
    }

    [Fact]
    public async Task AllCopies_EveryCopyInOrderThenMisc()
    {
        var rig = await RegisterRig.OpenAsync();

        await rig.Registers.WriteSrbAsync("SR DR7", Bits(0x0000_0401, 32), allCopies: true, ct: Ct);
        await rig.Registers.WriteSrbAsync("CS Sel", Bits(0xF000, 16), allCopies: true, ct: Ct);

        Assert.Equal(0x0401UL, rig.Core.Srb[0x006]);
        Assert.Contains(rig.Model.Commands, c => c.Code == MiscCommand && c.Value == 7 && c.Executed);
        Assert.Equal(0xF000UL, rig.Core.Srb[0x204]);
        Assert.Equal(0xF000UL, rig.Core.Srb[0x0E1]);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task WithoutAllCopies_OnlyTheSrbItself_NoMisc()
    {
        var rig = await RegisterRig.OpenAsync();

        await rig.Registers.WriteSrbAsync("SR DR7", Bits(0x0000_0401, 32), ct: Ct);
        await rig.Registers.WriteSrbAsync("CS Sel", Bits(0xF000, 16), ct: Ct);

        Assert.Equal(0x0401UL, rig.Core.Srb[0x006]);
        Assert.DoesNotContain(rig.Model.Commands, c => c.Code == MiscCommand);
        Assert.Equal(0xF000UL, rig.Core.Srb[0x0E1]);
        Assert.False(rig.Core.Srb.ContainsKey(0x204));
    }

    [Fact]
    public async Task AllCopies_AnSrbWithoutCopiesIsWrittenAlone()
    {
        var rig = await RegisterRig.OpenAsync();

        await rig.Registers.WriteSrbAsync("SR CR0", Bits(0x8000_0011, 32), allCopies: true, ct: Ct);

        Assert.Equal(0x8000_0011UL, rig.Core.Srb[0x000]);
        Assert.DoesNotContain(rig.Model.Commands, c => c.Code == MiscCommand);
    }

    [Fact]
    public async Task AllCopies_AValueTooWideForACopyWritesNothing()
    {
        var rig = await RegisterRig.OpenAsync();

        await Assert.ThrowsAsync<ArgumentException>(async () =>
            await rig.Registers.WriteSrbAsync("TR Limit", Bits(0x1_0000, 32), allCopies: true, ct: Ct));

        Assert.False(rig.Core.Srb.ContainsKey(0x21E));
        Assert.False(rig.Core.Srb.ContainsKey(0x08D));

        await rig.Registers.WriteSrbAsync("TR Limit", Bits(0xFFFF, 32), allCopies: true, ct: Ct);

        Assert.Equal(0xFFFFUL, rig.Core.Srb[0x21E]);
        Assert.Equal(0xFFFFUL, rig.Core.Srb[0x08D]);
    }

    [Fact]
    public async Task AllCopies_AMiscThatLetsTheCpuRun_WritesNothing()
    {
        var rig = await RegisterRig.OpenAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await rig.Registers.WriteSrbAsync("BAD_MISC", Bits(1, 32), allCopies: true, ct: Ct));

        Assert.False(rig.Core.Srb.ContainsKey(0x070));
        Assert.DoesNotContain(rig.Model.Commands, c => c.Code == MiscCommand);
    }

    [Fact]
    public async Task AccessRightsAndWidthsAreKept()
    {
        var rig = await RegisterRig.OpenAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await rig.Registers.WriteSrbAsync("RO_SRB", Bits(1, 32), ct: Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(async () => await rig.Registers.ReadSrbAsync("WO_SRB", ct: Ct));
        await Assert.ThrowsAsync<ArgumentException>(async () => await rig.Registers.WriteGprAsync("EAX", Bits(1, 64), ct: Ct));
    }

    private static BitString Bits(ulong value, int bits) => BitString.FromUInt128(value, bits);
}
