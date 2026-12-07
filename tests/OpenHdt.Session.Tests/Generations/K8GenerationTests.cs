using OpenHdt.Bits;
using OpenHdt.Hdt.Operations;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Generations;
using OpenHdt.Session.Run;

namespace OpenHdt.Session.Tests.Generations;

/// <summary>A K8 on the model: the 78-bit frame, family 8, the names of K8 and 64-bit GPRs.</summary>
public sealed class K8GenerationTests
{
    private const int WriteGpr = 0x3;
    private const int WriteSrb = 0x5;
    private const int SingleStep = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void TheCatalogFindsK8ByFamily()
    {
        var k8 = HdtGenerationCatalog.Find(8);

        Assert.NotNull(k8);
        Assert.Equal("K8", k8.Name);
    }

    [Fact]
    public async Task Open_TheContextRegistersAreFoundInAK8Set()
    {
        var rig = await OpenK8Async();

        Assert.Equal("K8", rig.Session.GenerationName);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task A64BitGpr_IsReadInOneCommand()
    {
        var rig = await OpenK8Async();
        rig.Core.Gpr[FakeHdtCore.Rip] = 0x1234_5678_9ABC_DEF0;

        Assert.Equal(BitString.FromUInt128(0x1234_5678_9ABC_DEF0, 64), await rig.Session.Registers.ReadGprAsync("rIP", ct: Ct));
    }

    [Fact]
    public async Task A64BitGpr_IsWrittenInOneCommand()
    {
        var rig = await OpenK8Async();

        await rig.Session.Registers.WriteGprAsync("R8", BitString.FromUInt128(0xFEDC_BA98_7654_3210, 64), ct: Ct);

        Assert.Equal(0xFEDC_BA98_7654_3210UL, rig.Core.Gpr[0x0B]);
        Assert.Equal(1, rig.Model.Commands.Count(c => c.Code == WriteGpr && c.Executed));
    }

    [Fact]
    public async Task A64BitSrbBelowEmem_GoesWholeInOneCommand()
    {
        var rig = await OpenK8Async();

        await rig.Session.Registers.WriteSrbAsync("SR DR0", BitString.FromUInt128(0x1122_3344_5566_7788, 64), ct: Ct);

        Assert.Equal(0x1122_3344_5566_7788UL, rig.Core.Srb[SessionRig.DrSrb(0)]);
        Assert.Equal(1, rig.Model.Commands.Count(c => c.Code == WriteSrb && c.Executed));
        Assert.Equal(BitString.FromUInt128(0x1122_3344_5566_7788, 64), await rig.Session.Registers.ReadSrbAsync("SR DR0", ct: Ct));
    }

    [Fact]
    public async Task A64BitSrbOfEmem_IsThePairNAndNPlus4()
    {
        var rig = await OpenK8Async();
        uint emem = SessionRig.K8EmemDr(0);

        await rig.Session.Registers.WriteSrbAsync("Emem DR0", BitString.FromUInt128(0xAABB_CCDD_EEFF_0011, 64), ct: Ct);

        Assert.Equal(0xEEFF_0011UL, rig.Core.Srb[emem]);
        Assert.Equal(0xAABB_CCDDUL, rig.Core.Srb[emem + 4]);
        Assert.Equal(BitString.FromUInt128(0xAABB_CCDD_EEFF_0011, 64), await rig.Session.Registers.ReadSrbAsync("Emem DR0", ct: Ct));
    }

    [Fact]
    public async Task HaltAndResume_WorkInTheFrameOfK8()
    {
        var rig = await OpenK8Async(startHalted: false);
        rig.Core.Gpr[FakeHdtCore.Rip] = 0xE858;

        var found = await rig.Session.Run.HaltAsync(Ct);
        var at = await CodeAddress.ReadAsync(rig.Session.Registers, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(RunState.Running, found);
        Assert.Equal(0xE858UL, at.Ip);
        Assert.False(rig.Model.IsHalted);
        Assert.Empty(rig.Model.Violations);
    }

    // the model does not set CS on a reset: CS 0010 left from before it is the old context, F000 comes with the step
    [Theory]
    [InlineData(HdtResetKind.ResumeReset)]
    [InlineData(HdtResetKind.ResumeInit)]
    public async Task ResetCpu_OneStepToTheResetVector(HdtResetKind kind)
    {
        var rig = await OpenK8Async();
        rig.Core.Srb[SessionRig.CsSelector] = 0x10;
        rig.Model.Stepped = _ => rig.Core.Srb[SessionRig.CsSelector] = 0xF000;

        await rig.Session.Run.ResetCpuAsync(kind, Ct);

        Assert.Equal(new CodeAddress(0xF000, FakeHdtCore.ResetRip), await CodeAddress.ReadAsync(rig.Session.Registers, ct: Ct));
        Assert.Equal([(int)kind.ToMiscCode(), SingleStep], rig.Miscs());
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task ResetBoard_OneStepToTheResetVector()
    {
        var rig = await OpenK8Async();
        rig.Core.Srb[SessionRig.CsSelector] = 0x10;
        rig.Model.Stepped = _ => rig.Core.Srb[SessionRig.CsSelector] = 0xF000;

        await rig.Session.Run.ResetBoardAsync(Ct);

        Assert.Equal(new CodeAddress(0xF000, FakeHdtCore.ResetRip), await CodeAddress.ReadAsync(rig.Session.Registers, ct: Ct));
        Assert.Equal([SingleStep], rig.Miscs());
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Reset_NotAtTheResetVectorAfterTheStep_IsRefused()
    {
        var rig = await OpenK8Async();
        rig.Core.Srb[SessionRig.CsSelector] = 0x10;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await rig.Session.Run.ResetCpuAsync(HdtResetKind.ResumeReset, Ct));

        Assert.Contains("0010:0000FFF0", error.Message);
        Assert.True(rig.Model.IsHalted);
    }

    private static Task<SessionRig> OpenK8Async(bool startHalted = true) =>
        SessionRig.OpenAsync(SessionRig.K8Set(), startHalted, family: 8, frame: 78);
}
