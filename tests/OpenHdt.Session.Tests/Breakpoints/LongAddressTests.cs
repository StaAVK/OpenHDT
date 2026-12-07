using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Breakpoints;

namespace OpenHdt.Session.Tests.Breakpoints;

/// <summary>
/// Breakpoints by 64-bit addresses: canonical ones of long mode on K8, 32 bits on K7; the linear address of the
/// instruction by the mode of the code: rIP in 64-bit code, CS base + EIP modulo 4 GiB otherwise.
/// </summary>
public sealed class LongAddressTests
{
    // a kernel address of Debian 12 amd64 on a BH_E4/E9 (2026-12-01)
    private const ulong Kernel = 0xFFFF_FFFF_B1B6_1C74;

    // linear 0x0000_0080_8060_4123: PML4E 1, PDPTE 2, PDE 3, PTE 4; tables at 0x10000..0x13000, the page at 0x555000
    private const ulong LongLinear = 0x0000_0080_8060_4123;

    private const ulong Pe = 1;
    private const ulong Pg = 1UL << 31;
    private const ulong Pae = 1 << 5;
    private const ulong Lma = 1UL << 10;
    private const ulong CodeL = 1 << 9;
    private const byte Code = 0x90;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task K8_AnExecuteBreakpointInTheKernel_TheWholeAddressGoesToDr0()
    {
        var rig = await K8Async();

        var point = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, Kernel, ct: Ct);

        Assert.Equal(Kernel, point.Address);
        Assert.Equal(Kernel, rig.Core.Srb[SessionRig.DrSrb(0)]);
        Assert.Equal(Kernel, rig.Core.Srb[SessionRig.IcDr(0)]);
        // a 64-bit SRB of Emem is two cells of 32 bits on K8: the low half, then the high one 4 above
        Assert.Equal(Kernel & uint.MaxValue, rig.Core.Srb[SessionRig.K8EmemDr(0)]);
        Assert.Equal(Kernel >> 32, rig.Core.Srb[SessionRig.K8EmemDr(0) + 4]);
        Assert.Empty(rig.Model.Violations);
    }

    [Theory]
    [InlineData(0x0000_8000_0000_0000UL)]
    [InlineData(0xFFFF_7FFF_FFFF_FFFFUL)]
    public async Task K8_ANonCanonicalAddress_IsRefused(ulong address)
    {
        var rig = await K8Async();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, address, ct: Ct));

        Assert.Empty(rig.Session.Breakpoints.List);
    }

    [Fact]
    public async Task K7_AnAddressAbove32Bits_IsRefused()
    {
        var rig = await SessionRig.OpenAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, Kernel, ct: Ct));

        Assert.Equal(0UL, rig.Core.Srb.GetValueOrDefault(SessionRig.DrSrb(0)));
    }

    // in 64-bit code the base of CS is not used: a base other than 0 must not move the address
    [Fact]
    public async Task K8_ASoftwareBreakpointIn64BitCode_IsKnownByRip_TheCsBaseAside()
    {
        var rig = await K8Async();
        LongModeTables(rig);
        rig.Core.Srb[SessionRig.CsAttributes] = CodeL;
        rig.Core.Srb[SessionRig.CsBase] = 0x1000;
        rig.Model.Memory[0x55_5123] = Code;
        var point = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, LongLinear, ct: Ct);
        rig.Model.Resumed = (model, _) =>
        {
            model.Cores[0].Gpr[FakeHdtCore.Rip] = LongLinear;
            model.HaltAfter(5);
        };

        await rig.Session.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.NotNull(stop);
        Assert.Same(point, stop.Hit);
        Assert.Equal(Code, rig.Model.Memory[0x55_5123]);
        Assert.Empty(rig.Model.Violations);
    }

    // outside 64-bit code the linear address is CS base + EIP, and it wraps at 4 GiB as the CPU forms it
    [Fact]
    public async Task K7_ASoftwareBreakpoint_IsKnownByCsBasePlusEip_Modulo4GiB()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Model.Memory[0x1000] = Code;
        var point = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, 0x1000, ct: Ct);
        rig.Model.Resumed = (model, _) =>
        {
            model.Cores[0].Srb[SessionRig.CsBase] = 0xFFFF_F000;
            model.Cores[0].Gpr[FakeHdtCore.Rip] = 0x2000;
            model.HaltAfter(5);
        };

        await rig.Session.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.NotNull(stop);
        Assert.Same(point, stop.Hit);
        Assert.Empty(rig.Model.Violations);
    }

    private static Task<SessionRig> K8Async() => SessionRig.OpenAsync(SessionRig.K8Set(), family: 8, frame: 78);

    private static void LongModeTables(SessionRig rig)
    {
        rig.Core.Srb[SessionRig.Cr0] = Pe | Pg;
        rig.Core.Srb[SessionRig.Cr3] = 0x10000;
        rig.Core.Srb[SessionRig.Cr4] = Pae;
        rig.Core.Msr[SessionRig.Efer] = Lma;
        Qword(rig, 0x10000 + 1 * 8, 0x11000 | 1);
        Qword(rig, 0x11000 + 2 * 8, 0x12000 | 1);
        Qword(rig, 0x12000 + 3 * 8, 0x13000 | 1);
        Qword(rig, 0x13000 + 4 * 8, 0x55_5000 | 1);
    }

    private static void Qword(SessionRig rig, ulong address, ulong value) =>
        rig.Model.WriteMemory(address, BitConverter.GetBytes(value));
}
