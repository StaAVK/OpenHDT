using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Breakpoints;

namespace OpenHdt.Session.Tests.Breakpoints;

/// <summary>Arming and disarming the debug registers, on the K7 names of the stand.</summary>
public sealed class SetTests
{
    private const int IcBkptSetup = 7;
    private const int FlushTlb = 8;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Execute_Slot0()
    {
        var rig = await SessionRig.OpenAsync();

        var breakpoint = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x000F_E858, ct: Ct);

        Assert.Equal(new Breakpoint(0, BreakpointKind.Execute, 0x000F_E858, 1, null, CoreSelection.All), breakpoint);
        Assert.Equal(0x402UL, rig.Core.Srb[SessionRig.Dr7]);
        Assert.Equal(0x000F_E858UL, rig.Core.Srb[SessionRig.DrSrb(0)]);
        Assert.Equal(0x000F_E858UL, rig.Core.Srb[SessionRig.EmemDr(0)]);
        Assert.Equal(0x000F_E858UL, rig.Core.Srb[SessionRig.IcDr(0)]);
        Assert.Equal([IcBkptSetup, IcBkptSetup], rig.Miscs());
        Assert.Equal(1UL, rig.Core.Msr[SessionRig.HdtCfg] & 1);
        Assert.Equal(0xFFFF_0FF0UL, rig.Core.Srb[SessionRig.Dr6]);
        Assert.Equal(0xFFFF_0FF0UL, rig.Core.Srb[SessionRig.Dr6Master]);
        Assert.Equal([breakpoint], rig.Session.Breakpoints.List);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Watches_RwAndLen()
    {
        var rig = await SessionRig.OpenAsync();

        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, 0x46C, 4, ct: Ct);
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Access, 0x500, 2, ct: Ct);

        // G0 G1; RW0 01 LEN0 11; RW1 11 LEN1 01
        Assert.Equal(0x400UL | 2 | 8 | 0b1101UL << 16 | 0b0111UL << 20, rig.Core.Srb[SessionRig.Dr7]);
        Assert.Equal(0x500UL, rig.Core.Srb[SessionRig.DrSrb(1)]);
    }

    [Fact]
    public async Task OtherDr7Bits_StayAsTheyWere()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.Dr7] = 0x2000;

        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);

        Assert.Equal(0x2402UL, rig.Core.Srb[SessionRig.Dr7]);
    }

    [Fact]
    public async Task Io_SetsCr4De_ClearPutsItBack()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.Cr4] = 0x10;

        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Io, 0x80, ct: Ct);

        Assert.Equal(0x18UL, rig.Core.Srb[SessionRig.Cr4]);
        Assert.Contains(FlushTlb, rig.Miscs());
        Assert.Equal(0x20000UL | 0x400 | 2, rig.Core.Srb[SessionRig.Dr7]);

        Assert.True(await rig.Session.Breakpoints.ClearAsync(BreakpointKind.Io, 0x80, Ct));

        Assert.Equal(0x10UL, rig.Core.Srb[SessionRig.Cr4]);
    }

    [Fact]
    public async Task Clear_TheLastPutsHdtConfigBack()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[SessionRig.HdtCfg] = 0x2;
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, 0x2000, 4, ct: Ct);

        Assert.Equal(0x3UL, rig.Core.Msr[SessionRig.HdtCfg]);

        await rig.Session.Breakpoints.ClearAsync(BreakpointKind.Execute, 0x1000, Ct);

        Assert.Equal(0x3UL, rig.Core.Msr[SessionRig.HdtCfg]);
        Assert.Equal(0UL, rig.Core.Srb[SessionRig.DrSrb(0)]);

        await rig.Session.Breakpoints.ClearAllAsync(Ct);

        Assert.Equal(0x2UL, rig.Core.Msr[SessionRig.HdtCfg]);
        Assert.Equal(0x400UL, rig.Core.Srb[SessionRig.Dr7]);
        Assert.Empty(rig.Session.Breakpoints.List);
        Assert.False(await rig.Session.Breakpoints.ClearAsync(BreakpointKind.Execute, 0x1000, Ct));
    }

    [Fact]
    public async Task Clear_RefusedOnARunningCpu_KeepsTheBreakpoint()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[SessionRig.HdtCfg] = 0x2;
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, 0x2000, 4, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);

        await Assert.ThrowsAnyAsync<Exception>(async () => await rig.Session.Breakpoints.ClearAllAsync(Ct));

        Assert.Single(rig.Session.Breakpoints.List);

        await rig.Session.Run.HaltAsync(Ct);
        await rig.Session.Breakpoints.ClearAllAsync(Ct);

        Assert.Empty(rig.Session.Breakpoints.List);
        Assert.Equal(0x400UL, rig.Core.Srb[SessionRig.Dr7]);
        Assert.Equal(0UL, rig.Core.Srb[SessionRig.DrSrb(0)]);
        Assert.Equal(0x2UL, rig.Core.Msr[SessionRig.HdtCfg]);

        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, 0x2000, 4, ct: Ct);

        Assert.Equal(0x3UL, rig.Core.Msr[SessionRig.HdtCfg]);
    }

    [Fact]
    public async Task Same_ReturnsTheExisting()
    {
        var rig = await SessionRig.OpenAsync();
        var first = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);
        int miscs = rig.Miscs().Count();

        Assert.Same(first, await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct));
        Assert.Equal(miscs, rig.Miscs().Count());
    }

    [Fact]
    public async Task Fifth_IsRefused()
    {
        var rig = await SessionRig.OpenAsync();
        for (uint i = 0; i < 4; i++)
            await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000 + i, ct: Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x2000, ct: Ct));
    }

    [Theory]
    [InlineData(BreakpointKind.Execute, 0x1000u, 2)]
    [InlineData(BreakpointKind.Write, 0x1000u, 3)]
    [InlineData(BreakpointKind.Write, 0x1002u, 4)]
    [InlineData(BreakpointKind.Io, 0x10000u, 1)]
    public async Task Bad_AreRefused(BreakpointKind kind, uint address, int length)
    {
        var rig = await SessionRig.OpenAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await rig.Session.Breakpoints.SetAsync(kind, address, length, ct: Ct));
        Assert.Empty(rig.Session.Breakpoints.List);
    }

    [Fact]
    public async Task ConditionOnExecute_IsRefused()
    {
        var rig = await SessionRig.OpenAsync();

        await Assert.ThrowsAsync<ArgumentException>(
            async () => await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, 1, new ValueCondition(1), ct: Ct));
    }

    [Fact]
    public async Task Reset_ClearsTheList()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x1000, ct: Ct);

        await rig.Session.Run.ResetCpuAsync(HdtResetKind.ResumeInit, Ct);

        Assert.Empty(rig.Session.Breakpoints.List);
        Assert.Equal(0, (await rig.Session.Breakpoints.SetAsync(BreakpointKind.Write, 0x2000, ct: Ct)).Slot);
    }
}
