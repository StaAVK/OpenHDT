using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Hdt.Testing.Cpu;

namespace OpenHdt.Hdt.Tests.Operations;

/// <summary>A CPU that left HDT by itself gets no command; halt takes it again.</summary>
public sealed class PdmHdtCpuLeftHdtTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public static TheoryData<string> Operations =>
    [
        "gpr", "write gpr", "srb", "write srb", "msr", "write msr", "memory", "write memory", "io", "write io", "resume", "step", "misc", "reset cpu",
    ];

    [Theory]
    [MemberData(nameof(CpuRig.EveryFormatAndAdapter), MemberType = typeof(CpuRig))]
    public async Task Operation_AfterTheCpuLeftHdt_ThrowsLeftHdt_ThenHaltTakesItAgain(ModelFrameFormat format, AdapterKind kind)
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(format, kind);
        model.Cores[0].Gpr[0] = 0x1234;
        int commands = model.Commands.Count;

        model.LeaveHdt();
        var error = await Assert.ThrowsAsync<HdtException>(async () => await cpu.ReadGprByNumberAsync(0, Ct));

        Assert.Equal(HdtError.LeftHdt, error.Error);
        Assert.False(cpu.IsInHdt);
        Assert.Equal(commands, model.Commands.Count);

        await cpu.HaltAsync(Ct);

        Assert.True(cpu.IsInHdt);
        Assert.Equal(0x1234UL, await cpu.ReadGprByNumberAsync(0, Ct));
        Assert.Empty(model.Violations);
    }

    [Theory]
    [MemberData(nameof(Operations))]
    public async Task EveryCheckedOperation_SendsNothingToACpuThatLeftHdt(string operation)
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(ModelFrameFormat.Frame38, AdapterKind.Fake);
        int commands = model.Commands.Count;

        model.LeaveHdt();
        var error = await Assert.ThrowsAsync<HdtException>(async () => await RunAsync(cpu, operation));

        Assert.Equal(HdtError.LeftHdt, error.Error);
        Assert.Equal(commands, model.Commands.Count);
        Assert.Empty(model.Violations);
    }

    [Fact]
    public async Task HaltIsHaltedAndResetBoard_DoNotThrowLeftHdt()
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(ModelFrameFormat.Frame38, AdapterKind.Fake);

        model.LeaveHdt();
        Assert.False(await cpu.IsHaltedAsync(Ct));

        await cpu.HaltAsync(Ct);
        model.LeaveHdt();
        await cpu.HaltAsync(Ct);

        Assert.True(cpu.IsInHdt);

        model.LeaveHdt();
        await cpu.ResetBoardAsync(Ct);

        Assert.True(cpu.IsInHdt);
        Assert.Empty(model.Violations);
    }

    [Fact]
    public async Task CheckReadyOff_NoReadOfDbrdyBeforeAnOperation()
    {
        var rig = await CpuRig.OpenAsync(AdapterKind.Fake, new FakeHdtCpuOptions { StartHalted = true });
        var cpu = rig.Cpu(options: new HdtCpuOptions { CheckReady = false });
        await cpu.HaltAsync(Ct);
        int reads = rig.Model.DebugReadyReads;

        await cpu.ReadGprByNumberAsync(0, Ct);

        Assert.Equal(reads, rig.Model.DebugReadyReads);
    }

    [Fact]
    public async Task CheckReadyOn_OneReadOfDbrdyPerOperation_EvenForALongBlock()
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(ModelFrameFormat.Frame38, AdapterKind.Fake);
        int reads = model.DebugReadyReads;

        await cpu.ReadMemoryAsync(0x1000, 4 * 200, ct: Ct);                 // several batches of 64 dwords

        Assert.Equal(reads + 1, model.DebugReadyReads);
    }

    private static async Task RunAsync(PdmHdtCpu cpu, string operation)
    {
        switch (operation)
        {
            case "gpr":
                await cpu.ReadGprByNumberAsync(0, Ct);
                break;
            case "write gpr":
                await cpu.WriteGprByNumberAsync(0, 1, Ct);
                break;
            case "srb":
                await cpu.ReadSrbAsync(0xE1, Ct);
                break;
            case "write srb":
                await cpu.WriteSrbAsync(0xE1, 1, Ct);
                break;
            case "msr":
                await cpu.ReadMsrAsync(0x10, Ct);
                break;
            case "write msr":
                await cpu.WriteMsrAsync(0x10, 1, Ct);
                break;
            case "memory":
                await cpu.ReadMemoryAsync(0x1000, 4, ct: Ct);
                break;
            case "write memory":
                await cpu.WriteMemoryAsync(0x1000, new byte[4], ct: Ct);
                break;
            case "io":
                await cpu.ReadIoAsync(0x80, HdtIoWidth.Byte, Ct);
                break;
            case "write io":
                await cpu.WriteIoAsync(0x80, HdtIoWidth.Byte, 0, Ct);
                break;
            case "resume":
                await cpu.ResumeAsync(ct: Ct);
                break;
            case "step":
                await cpu.StepAsync(Ct);
                break;
            case "misc":
                await cpu.MiscAsync(HdtMiscKind.ExitWait, Ct);
                break;
            case "reset cpu":
                await cpu.ResetCpuAsync(HdtResetKind.ResumeInit, Ct);
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(operation), operation, null);
        }
    }
}
