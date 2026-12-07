using OpenHdt.Bits;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Run;

namespace OpenHdt.Session.Tests.Lease;

/// <summary>The lease of the adapter and what the session forgets with it.</summary>
public sealed class LeaseTests
{
    private const int Resume = 6;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Open_HoldsTheAdapter_AndLeavesTheCpuAsFound(bool halted)
    {
        var rig = await SessionRig.OpenAsync(startHalted: halted);

        Assert.True(rig.Session.IsHeld);
        Assert.Equal(halted, rig.Model.IsHalted);
        Assert.Equal("K7", rig.Session.GenerationName);
        Assert.Equal(SessionRig.K7Idcode, rig.Session.Idcode);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Open_ARunningCpuHaltedByTheHdtInstruction_IsLetGo()
    {
        var rig = await SessionRig.OpenAsync(startHalted: false, haltsOnHdtInstruction: true);

        Assert.False(rig.Model.IsHalted);
        Assert.Equal([Resume], rig.Miscs());
        Assert.Empty(rig.Model.Violations);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, false)]
    public async Task Open_NotHaltedByTheHdtInstruction_SendsNoResume(bool halted, bool haltsOnHdtInstruction)
    {
        var rig = await SessionRig.OpenAsync(startHalted: halted, haltsOnHdtInstruction: haltsOnHdtInstruction);

        Assert.Equal(halted, rig.Model.IsHalted);
        Assert.Empty(rig.Miscs());
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Release_ThenACall_TakesTheAdapterAgain()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Gpr[FakeHdtCore.Rip] = 0xE858;

        await rig.Session.ReleaseAsync(Ct);

        Assert.False(rig.Session.IsHeld);
        Assert.True(rig.Model.IsHalted);

        var found = await rig.Session.Run.HaltAsync(Ct);

        Assert.True(rig.Session.IsHeld);
        Assert.Equal(2, rig.Adapters);
        Assert.Equal(RunState.Halted, found);
        Assert.Equal(0xE858UL, (await CodeAddress.ReadAsync(rig.Session.Registers, ct: Ct)).Ip);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Release_WhileWatched_ThePollsDoNotTakeTheAdapterAgain()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Run.ResumeAsync(Ct);

        await rig.Session.ReleaseAsync(Ct);
        await Task.Delay(50, Ct);

        Assert.False(rig.Session.IsHeld);
        Assert.Equal(1, rig.Adapters);
    }

    [Fact]
    public async Task Acquire_AnotherIdcode_IsRefused()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.ReleaseAsync(Ct);
        rig.ReplaceBoard(0x006A_1003);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await rig.Session.AcquireAsync(Ct));

        Assert.False(rig.Session.IsHeld);
    }

    [Fact]
    public async Task Release_ForgetsTheShortState()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.Registers.WriteGprAsync("rIP", BitString.FromUInt128(0x1000, 32), ct: Ct);

        await rig.Session.ReleaseAsync(Ct);
        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(Resume, rig.Miscs().Last());
    }

    [Fact]
    public async Task LeftHdt_DoesNotSurviveALease()
    {
        var rig = await SessionRig.OpenAsync();
        await rig.Session.ReleaseAsync(Ct);
        rig.Model.LeaveHdt();

        var found = await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(RunState.Running, found);
        Assert.Equal(RunState.Halted, await rig.Session.Run.ReadStateAsync(Ct));
    }

    [Theory]
    [InlineData("rIP", null)]
    [InlineData("CS Sel", null)]
    [InlineData("SR CR0", null)]
    [InlineData("CS Attr.", "D")]
    [InlineData("SR CR4", null)]
    [InlineData("DebugStatus", null)]
    [InlineData("DebugStatus", "Sys Manage Mode Active")]
    [InlineData("BU_CR3", null)]
    [InlineData("rFLAG", null)]
    [InlineData("CS Base", null)]
    [InlineData("SR DR3", null)]
    [InlineData("Emem DR6", null)]
    [InlineData("SR DR7", null)]
    [InlineData("HDT_CFG", null)]
    [InlineData("HDT_CFG", "HDT_DBG")]
    [InlineData("Upper 4 bits Phys Addr", null)]
    public async Task Open_ASetWithoutAContextRegister_IsRefused(string register, string? field)
    {
        var error = await Assert.ThrowsAsync<KeyNotFoundException>(
            async () => await SessionRig.OpenAsync(SessionRig.SetWithout(register, field)));

        Assert.Contains(field ?? register, error.Message);
    }

    // the compound of the database gone: its copies would no longer be written together
    [Theory]
    [InlineData("CR4")]
    [InlineData("DR3")]
    [InlineData("DR6")]
    [InlineData("DR7")]
    public async Task Open_AContextRegisterWithoutCopies_IsRefused(string compound)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await SessionRig.OpenAsync(SessionRig.SetWithout(compound)));

        Assert.Contains("has no copies", error.Message);
    }

    [Theory]
    [InlineData("D")]
    [InlineData("Sys Manage Mode Active")]
    [InlineData("HDT_DBG")]
    public async Task Open_AContextFieldWiderThanABit_IsRefused(string field)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await SessionRig.OpenAsync(SessionRig.SetWithWideField(field)));

        Assert.Contains(field, error.Message);
    }

    [Fact]
    public async Task Open_UnknownIdcode_IsRefused()
    {
        var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await SessionRig.OpenAsync(idcode: 0x006A_1003));

        Assert.Contains("not in the database", error.Message);
    }

    [Fact]
    public async Task Open_AFamilyNoGenerationServes_IsRefused()
    {
        var error = await Assert.ThrowsAsync<NotSupportedException>(async () => await SessionRig.OpenAsync(family: 10));

        Assert.Contains("no generation for family 10", error.Message);
    }

    [Theory]
    [InlineData(8, 5)]                          // a K8 rev G found as the K7 of its part
    [InlineData(5, 8)]
    public async Task Open_AnIrLengthNotTheRecords_IsRefused_WithOnlyOnesLoaded(int boardIrBits, int recordIrBits)
    {
        var (rig, error) = await SessionRig.OpenFailingAsync(irBits: boardIrBits, recordIrBits: recordIrBits);

        Assert.IsType<NotSupportedException>(error);
        Assert.Contains($"IR is {boardIrBits} bits, the database record Made-up CPU has {recordIrBits}", error.Message);
        Assert.Equal((1u << boardIrBits) - 1, rig.Instruction);
        Assert.Empty(rig.Model.Commands);
    }

    [Fact]
    public async Task Open_AnHdtRegisterNotTheRecordsFrame_IsRefused()
    {
        // 5 bits of IR on both: a K8 rev E against a K7 record, told apart by the HDT register alone
        var (rig, error) = await SessionRig.OpenFailingAsync(frame: 78, recordFrame: 38);

        Assert.IsType<NotSupportedException>(error);
        Assert.Contains("the HDT register is 78 bits, the database record Made-up CPU has a frame of 38", error.Message);
        Assert.Equal(0x1Fu, rig.Instruction);
        Assert.DoesNotContain(rig.Model.Commands, c => c.Code != 0);
    }

    [Fact]
    public async Task Open_MeasuresTheTap_AndLeavesBypassInIr()
    {
        var rig = await SessionRig.OpenAsync(startHalted: false);

        Assert.True(rig.Session.IsHeld);
        Assert.Equal(0x1Fu, rig.Instruction);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task OpenAndAcquire_TheIrLengthComesFromTheCpuRecord()
    {
        // a TAP of 8 bits: IDCODE is read after a reset, the link loads HDT in 8 bits as the record says
        var rig = await SessionRig.OpenAsync(irBits: 8);
        rig.Core.Gpr[FakeHdtCore.Rip] = 0xE858;
        await rig.Session.ReleaseAsync(Ct);

        await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(0xE858UL, (await CodeAddress.ReadAsync(rig.Session.Registers, ct: Ct)).Ip);
        Assert.Equal(2, rig.Adapters);
        Assert.Empty(rig.Model.Violations);
    }
}
