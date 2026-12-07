using OpenHdt.Bits;
using OpenHdt.Hdt.Operations;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Run;

namespace OpenHdt.Session.Tests.Run;

/// <summary>Resets halt the CPU at the reset vector and forget a written context.</summary>
public sealed class ResetTests
{
    private const int Resume = 6;
    private const int SingleStep = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(HdtResetKind.ResumeReset)]
    [InlineData(HdtResetKind.ResumeInit)]
    public async Task ResetCpu_AtTheResetVector(HdtResetKind kind)
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Gpr[FakeHdtCore.Rip] = 0xE858;

        await rig.Session.Run.ResetCpuAsync(kind, Ct);

        Assert.Equal(FakeHdtCore.ResetRip, (await CodeAddress.ReadAsync(rig.Session.Registers, ct: Ct)).Ip);
        Assert.Equal(1, rig.Model.Resets);
        Assert.DoesNotContain(SingleStep, rig.Miscs());
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task ResetBoard_AtTheResetVector_ContextForgotten()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Registers.WriteGprAsync("rIP", BitString.FromUInt128(0x1000, 32), ct: Ct);

        await rig.Session.Run.ResetBoardAsync(Ct);
        var at = await CodeAddress.ReadAsync(rig.Session.Registers, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(FakeHdtCore.ResetRip, at.Ip);
        Assert.Equal([Resume], rig.Miscs());
        Assert.Empty(rig.Model.Violations);
    }
}
