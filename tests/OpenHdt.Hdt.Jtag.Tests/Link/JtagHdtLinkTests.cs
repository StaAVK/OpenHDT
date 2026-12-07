using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Jtag.Link;
using OpenHdt.Hdt.Operations;
using OpenHdt.Hdt.Pipeline;
using OpenHdt.Hdt.Testing.Cpu;

namespace OpenHdt.Hdt.Jtag.Tests.Link;

/// <summary>
/// The link of one CPU.
/// </summary>
public sealed class JtagHdtLinkTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Reads_GoInOneTransfer_WithGapsAndANopAtTheEnd()
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted());
        rig.Cpu.Cores[0].Gpr[0] = 0x11;
        rig.Cpu.Cores[0].Gpr[FakeHdtCore.Rip] = 0xE858;
        var batch = rig.NewBatch();

        var rax = batch.Command(HdtCommandCode.ReadGpr, 0);
        var rip = batch.Command(HdtCommandCode.ReadGpr, FakeHdtCore.Rip);
        await rig.Link.ExecuteAsync(batch, Ct);

        Assert.Equal(0x11UL, rax.Data);
        Assert.Equal(0xE858UL, rip.Data);
        Assert.Equal(
            ["IR 5 06", "DR 38 0A 00 00 00 00", "IDLE 4", "DR 38 4A 02 00 00 00", "IDLE 4", "DR 38 00 00 00 00 00"],
            Assert.Single(rig.Adapter.Transfers));
        Assert.Empty(rig.Cpu.Violations);
    }

    [Theory]
    [InlineData(ModelFrameFormat.Frame74, 1, 74)]
    [InlineData(ModelFrameFormat.Frame78, 2, 78)]
    [InlineData(ModelFrameFormat.Frame80, 4, 80)]
    public async Task EveryFormat_ScansItsFrameLength(ModelFrameFormat format, int cores, int bits)
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted(format, cores));
        var core = cores - 1;
        rig.Cpu.Cores[core].Gpr[1] = 0x8000_0000_0000_0080;
        var batch = rig.NewBatch();

        var read = batch.Command(HdtCommandCode.ReadGpr, 1, CoreSelection.Single(core));
        await rig.Link.ExecuteAsync(batch, Ct);

        Assert.Equal(0x8000_0000_0000_0080UL, read.Data);
        Assert.Equal(bits, int.Parse(rig.Adapter.Transfers[0][1].Split(' ')[1]));
        Assert.Empty(rig.Cpu.Violations);
    }

    [Fact]
    public async Task OutOfHdt_TheCpuCannotTakeCommands()
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted());
        await rig.LeaveAsync();

        var refused = rig.NewBatch();
        refused.Command(HdtCommandCode.ReadGpr, 0);
        var error = await Assert.ThrowsAsync<HdtException>(() => rig.Link.ExecuteAsync(refused, Ct).AsTask());

        Assert.Equal(HdtError.NotInHdt, error.Error);
        Assert.Empty(rig.Adapter.Transfers);
    }

    [Fact]
    public async Task NotInHdt_IsCheckedAtTheCommandsPlace_BeforeAnythingIsSent()
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted());
        var batch = rig.NewBatch();

        batch.Command(HdtCommandCode.ReadGpr, 0);
        batch.Leave();
        batch.Command(HdtCommandCode.ReadGpr, 0);
        var error = await Assert.ThrowsAsync<HdtException>(() => rig.Link.ExecuteAsync(batch, Ct).AsTask());

        Assert.Equal(HdtError.NotInHdt, error.Error);
        Assert.Empty(rig.Adapter.Transfers);
        Assert.True(rig.Link.IsInHdt);
    }

    [Fact]
    public async Task Leave_FetchesTheOwedAnswer_ThenLoadsBypass()
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted());
        rig.Cpu.Cores[0].Gpr[0] = 0x42;
        var batch = rig.NewBatch();

        var rax = batch.Command(HdtCommandCode.ReadGpr, 0);
        batch.Leave();
        await rig.Link.ExecuteAsync(batch, Ct);

        var transfer = Assert.Single(rig.Adapter.Transfers);
        Assert.Equal(0x42UL, rax.Data);
        Assert.Equal(["IR 5 06", "DR", "IDLE 4", "DR", "IR 5 1F"], transfer.Select(c => c.StartsWith("DR") ? "DR" : c));
        Assert.False(rig.Link.IsInHdt);
        Assert.Equal(0x1Fu, rig.Model.Instruction(0));
        Assert.Empty(rig.Cpu.Violations);
    }

    [Fact]
    public async Task Enter_SendsNothing_AndTheCpuTakesFramesAfterIt()
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted());
        await rig.LeaveAsync();
        rig.Cpu.Cores[0].Gpr[0] = 0x42;

        var enter = rig.NewBatch();
        enter.Enter();
        await rig.Link.ExecuteAsync(enter, Ct);

        Assert.Empty(rig.Adapter.Transfers);
        Assert.True(rig.Link.IsInHdt);

        var leaveAndEnter = rig.NewBatch();
        leaveAndEnter.Leave();
        leaveAndEnter.Enter();
        var rax = leaveAndEnter.Command(HdtCommandCode.ReadGpr, 0);
        await rig.Link.ExecuteAsync(leaveAndEnter, Ct);

        Assert.Equal(0x42UL, rax.Data);
        Assert.Equal("IR 5 06", Assert.Single(rig.Adapter.Transfers).Last(c => c.StartsWith("IR")));
        Assert.Empty(rig.Cpu.Violations);
    }

    [Fact]
    public async Task SystemReset_DrivesSrst_AtItsPlace()
    {
        var rig = await LinkRig.OpenAsync(null, LinkRig.Halted(), systemReset: true);
        var batch = rig.NewBatch();

        batch.Leave();
        batch.SystemReset(true);
        batch.SystemReset(false);
        await rig.Link.ExecuteAsync(batch, Ct);

        Assert.True(rig.Link.CanResetSystem);
        Assert.Equal(["IR 5 1F", "SET SRST# 1", "SET SRST# 0"], Assert.Single(rig.Adapter.Transfers));
    }

    [Fact]
    public async Task SystemReset_WithoutSrst_IsRefusedBeforeAnythingIsSent()
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted());
        var batch = rig.NewBatch();

        batch.DebugRequest(true);
        batch.SystemReset(true);

        Assert.False(rig.Link.CanResetSystem);
        await Assert.ThrowsAsync<NotSupportedException>(() => rig.Link.ExecuteAsync(batch, Ct).AsTask());
        Assert.Empty(rig.Adapter.Transfers);
        Assert.True(batch.IsExecuted);
    }

    [Fact]
    public async Task Resync_ResetsTheTap_AndTheNextScanSelectsAgain()
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted());
        var request = rig.NewBatch();

        request.Resync();
        request.DebugRequest(true);
        await rig.Link.ExecuteAsync(request, Ct);

        Assert.Equal(["ResetTapCommand", "SET DBREQ# 1"], Assert.Single(rig.Adapter.Transfers));

        var batch = rig.NewBatch();
        batch.Resync();
        var rax = batch.Command(HdtCommandCode.ReadGpr, 0);
        await rig.Link.ExecuteAsync(batch, Ct);

        // a transfer with commands starts with the IR scan; after the reset the IR is selected again
        Assert.Equal(0UL, rax.Data);
        Assert.Equal(["IR 5 06", "ResetTapCommand", "IR 5 06", "DR", "IDLE 4", "DR"],
            rig.Adapter.Transfers[1].Select(c => c.StartsWith("DR") ? "DR" : c));
    }

    [Fact]
    public async Task Idle_IsCountedInClocksOfTheAdapter()
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted());
        // idle clocks need Run-Test/Idle; a fresh adapter is in Test-Logic-Reset until the first scan
        var first = rig.NewBatch();
        first.Command(HdtCommandCode.ReadGpr, 0);
        await rig.Link.ExecuteAsync(first, Ct);
        rig.Adapter.Transfers.Clear();

        var atDefault = rig.NewBatch();
        atDefault.Idle(TimeSpan.FromMicroseconds(5));
        await rig.Link.ExecuteAsync(atDefault, Ct);

        await rig.Adapter.SetClockAsync(1_000_000, Ct);
        var atOneMegahertz = rig.NewBatch();
        atOneMegahertz.Idle(TimeSpan.FromMicroseconds(5));
        atOneMegahertz.Idle(TimeSpan.FromTicks(1));
        await rig.Link.ExecuteAsync(atOneMegahertz, Ct);

        Assert.Equal(["IDLE 50"], rig.Adapter.Transfers[0]);              // 10 MHz until the adapter is told a clock
        Assert.Equal(["IDLE 5", "IDLE 1"], rig.Adapter.Transfers[1]);     // never shorter than asked
    }

    [Fact]
    public async Task WaitReady_PollsInTransfersOfItsOwn_ThenGoesOn()
    {
        var rig = await LinkRig.OpenAsync(new FakeHdtCpuOptions { StartHalted = true, WbinvdBusyAnswers = 3 });
        rig.Cpu.Cores[0].Gpr[0] = 0x42;
        var batch = rig.NewBatch();

        var wbinvd = batch.Command(HdtCommandCode.Misc, (ulong)HdtMiscCode.Wbinvd, answer: HdtAnswer.WaitReady);
        var rax = batch.Command(HdtCommandCode.ReadGpr, 0);
        await rig.Link.ExecuteAsync(batch, Ct);

        Assert.Equal(9UL, wbinvd.Data);
        Assert.Equal(0x42UL, rax.Data);
        Assert.Equal(5, rig.Adapter.Transfers.Count);   // command and its NOP, three polls, the rest
        Assert.Empty(rig.Cpu.Violations);
    }

    [Fact]
    public async Task WaitReady_GivesUpAfterThePolls()
    {
        var rig = await LinkRig.OpenAsync(new JtagHdtLinkOptions { ReadyPolls = 3 },
            new FakeHdtCpuOptions { StartHalted = true, WbinvdBusyAnswers = 10 });
        var batch = rig.NewBatch();

        batch.Command(HdtCommandCode.Misc, (ulong)HdtMiscCode.Wbinvd, answer: HdtAnswer.WaitReady);
        var error = await Assert.ThrowsAsync<HdtException>(() => rig.Link.ExecuteAsync(batch, Ct).AsTask());

        Assert.Equal(HdtError.NotReady, error.Error);
        Assert.Equal(4, rig.Adapter.Transfers.Count);
    }

    [Fact]
    public async Task UnexpectedNotReady_Throws_AndSendsNothingAgain()
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted());
        var batch = rig.NewBatch();

        var wbinvd = batch.Command(HdtCommandCode.Misc, 9);
        var rax = batch.Command(HdtCommandCode.ReadGpr, 0);
        var error = await Assert.ThrowsAsync<HdtException>(() => rig.Link.ExecuteAsync(batch, Ct).AsTask());

        Assert.Equal(HdtError.NotReady, error.Error);
        Assert.False(wbinvd.HasResponse);
        Assert.False(rax.HasResponse);
        Assert.Single(rig.Adapter.Transfers);
        Assert.Single(rig.Cpu.Violations);               // the model saw READ_GPR lost, as the board would
    }

    [Fact]
    public async Task Step_WithoutAnswer_AndALookAtDbrdyInTheSameTransfer()
    {
        var rig = await LinkRig.OpenAsync(new FakeHdtCpuOptions { StartHalted = true, StepReads = 0 });
        rig.Cpu.Stepped = cpu => cpu.Cores[0].Gpr[FakeHdtCore.Rip] += 1;
        var batch = rig.NewBatch();

        var step = batch.Command(HdtCommandCode.Misc, (ulong)HdtMiscCode.SingleStep, answer: HdtAnswer.None);
        batch.Idle(TimeSpan.FromMicroseconds(5));
        var ready = batch.ReadDebugReady();
        await rig.Link.ExecuteAsync(batch, Ct);

        Assert.True(ready.Level);
        Assert.False(step.HasResponse);
        Assert.Equal(1UL, rig.Cpu.Cores[0].Gpr[FakeHdtCore.Rip]);
        Assert.Equal(["IR 5 06", "DR 38 7E 01 00 00 00", "IDLE 50", "READ DBRDY"], Assert.Single(rig.Adapter.Transfers));
        Assert.Empty(rig.Cpu.Violations);
    }

    [Fact]
    public async Task LinesOnly_NeedNoIrScan()
    {
        var rig = await LinkRig.OpenAsync(new FakeHdtCpuOptions { HaltReads = 0 });
        await rig.LeaveAsync();
        var batch = rig.NewBatch();

        batch.DebugRequest(true);
        var ready = batch.ReadDebugReady();
        await rig.Link.ExecuteAsync(batch, Ct);

        Assert.True(ready.Level);
        Assert.Equal(["SET DBREQ# 1", "READ DBRDY"], Assert.Single(rig.Adapter.Transfers));
    }

    [Fact]
    public async Task Batch_RunsOnce_OnTheLinkItWasMadeFor()
    {
        var rig = await LinkRig.OpenAsync(LinkRig.Halted());
        var batch = rig.NewBatch();
        batch.Command(HdtCommandCode.ReadGpr, 0);
        await rig.Link.ExecuteAsync(batch, Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(() => rig.Link.ExecuteAsync(batch, Ct).AsTask());

        var foreign = new HdtBatch(new Frame38Codec());
        foreign.Command(HdtCommandCode.ReadGpr, 0);

        await Assert.ThrowsAsync<ArgumentException>(() => rig.Link.ExecuteAsync(foreign, Ct).AsTask());
        Assert.Single(rig.Adapter.Transfers);
    }

    [Fact]
    public async Task LateAnswer_AfterTheClosingNop_IsPolled_NothingWasLost()
    {
        var rig = await LinkRig.OpenAsync(new FakeHdtCpuOptions { StartHalted = true, ReadBusyAnswers = 2 });
        rig.Cpu.WriteMemory(0x64, [0x1C]);
        var batch = rig.NewBatch();

        batch.Command(HdtCommandCode.LoadAddress, 0x64);
        var read = batch.Command(HdtCommandCode.Read, 0);
        await rig.Link.ExecuteAsync(batch, Ct);

        Assert.Equal(0x1CUL, read.Data);
        Assert.Equal(3, rig.Adapter.Transfers.Count);   // the batch, then two polls
        Assert.Empty(rig.Cpu.Violations);
    }

    [Fact]
    public async Task LateAnswer_WithACommandBehind_Throws()
    {
        var rig = await LinkRig.OpenAsync(new FakeHdtCpuOptions { StartHalted = true, ReadBusyAnswers = 1 });
        var batch = rig.NewBatch();

        batch.Command(HdtCommandCode.LoadAddress, 0x1000);
        batch.Command(HdtCommandCode.Read, 2);
        batch.Command(HdtCommandCode.Read, 2);
        var error = await Assert.ThrowsAsync<HdtException>(() => rig.Link.ExecuteAsync(batch, Ct).AsTask());

        Assert.Equal(HdtError.NotReady, error.Error);
        Assert.Single(rig.Cpu.Violations);               // the second READ went to a busy CPU
    }

    [Theory]
    [InlineData(2)]
    [InlineData(33)]
    public void TheIrMustHoldTheHdtInstruction(int irBits)
    {
        var rig = LinkRig.Halted();

        Assert.Throws<ArgumentOutOfRangeException>(() =>
            new JtagHdtLink(new RecordingAdapter(null!), irBits, new JtagHdtNode(LinkRig.Codec(rig.Format))));
    }
}
