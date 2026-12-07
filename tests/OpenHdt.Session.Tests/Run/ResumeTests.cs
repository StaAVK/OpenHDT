using OpenHdt.Bits;
using OpenHdt.Hdt.Testing.Cpu;

namespace OpenHdt.Session.Tests.Run;

/// <summary>
/// The resume code from the short state: RESUME_IP only after the architectural context was written; after
/// MSRs and debug registers RESUME, or a live BIOS gets spoiled [H].
/// </summary>
public sealed class ResumeTests
{
    private const int ResumeIp = 0;
    private const int Resume = 6;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task NothingWritten_Resume()
    {
        var rig = await SessionRig.OpenAsync();

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(Resume, rig.Miscs().Last());
    }

    [Fact]
    public async Task GprByName_ResumeIp_OnceOnly()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Registers.WriteGprAsync("rIP", Bits(0x1000, 32), ct: Ct);

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(ResumeIp, rig.Miscs().Last());

        await rig.Session.Run.HaltAsync(Ct);
        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(Resume, rig.Miscs().Last());
    }

    [Fact]
    public async Task AllCopiesOfContext_ResumeIp()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Registers.WriteSrbAsync("CS Sel", Bits(0xF000, 16), allCopies: true, ct: Ct);

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(ResumeIp, rig.Miscs().Last());
    }

    // a debug SRB is written like any other: RESUME_IP spoils nothing after it (K8 DH_E6, 2026-11-26)
    [Fact]
    public async Task DebugRegister_ResumeIp()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Registers.WriteSrbAsync("SR DR7", Bits(0x400, 32), allCopies: true, ct: Ct);
        await rig.Session.Raw.WriteSrbAsync(SessionRig.Dr7, 0x400, ct: Ct);

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(ResumeIp, rig.Miscs().Last());
    }

    [Fact]
    public async Task Msr_Resume()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Registers.WriteMsrAsync("SYS_CFG", Bits(0x1, 64), ct: Ct);
        await rig.Session.Raw.WriteMsrAsync(SessionRig.SysCfg, 0x1, ct: Ct);

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(Resume, rig.Miscs().Last());
    }

    [Fact]
    public async Task SrbByNumber_ResumeIp()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Raw.WriteSrbAsync(SessionRig.CsSelector, 0xF000, ct: Ct);

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(ResumeIp, rig.Miscs().Last());
    }

    [Fact]
    public async Task GprByNumber_ResumeIp()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Raw.WriteGprAsync(FakeHdtCore.Rip, 0x1000, ct: Ct);

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(ResumeIp, rig.Miscs().Last());
    }

    private static BitString Bits(ulong value, int bits) => BitString.FromUInt128(value, bits);
}
