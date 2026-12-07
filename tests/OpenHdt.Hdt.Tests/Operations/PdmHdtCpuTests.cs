using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Operations;
using OpenHdt.Hdt.Pipeline;
using OpenHdt.Hdt.Testing.Cpu;

namespace OpenHdt.Hdt.Tests.Operations;

/// <summary>
/// The operations of <see cref="PdmHdtCpu"/> on the CPU model of every frame format, through both adapters (stage 2,
/// criterion 3). Every test of correct use also expects the model to have seen no violation.
/// </summary>
public sealed class PdmHdtCpuTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [MemberData(nameof(CpuRig.EveryFormatAndAdapter), MemberType = typeof(CpuRig))]
    public async Task Halt_ARunningCpu_AndReleaseTheRequest(ModelFrameFormat format, AdapterKind kind)
    {
        var rig = await CpuRig.OpenAsync(kind, new FakeHdtCpuOptions { Format = format, HaltReads = 3 });
        var cpu = rig.Cpu();

        Assert.False(await cpu.IsHaltedAsync(Ct));

        await cpu.HaltAsync(Ct);

        Assert.True(cpu.IsInHdt);
        Assert.True(rig.Model.IsHalted);
        Assert.False(rig.Model.DebugRequest);
        Assert.Empty(rig.Model.Violations);
    }

    // on a dual core K8 one core may run while the other is in HDT: DBRDY is high, and only DBREQ# halts the running one
    // [H]. DBRDY high already, the request is held for one transfer, far longer than a core takes to halt: the model
    // halts it at once
    [Fact]
    public async Task Halt_OneCoreRunning_DbrdyHigh_StillRequestsTheHalt()
    {
        var rig = await CpuRig.OpenAsync(AdapterKind.Fake, new FakeHdtCpuOptions { Format = ModelFrameFormat.Frame78, Cores = 2, HaltReads = 0 });
        var cpu = rig.Cpu();
        await cpu.HaltAsync(Ct);
        var one = rig.Cpu(CoreSelection.Single(1));
        await one.IsHaltedAsync(Ct);
        await one.ResumeAsync(ct: Ct);

        Assert.False(rig.Model.Cores[1].IsHalted);
        Assert.True(rig.Model.IsHalted);

        await cpu.HaltAsync(Ct);

        Assert.True(rig.Model.Cores[1].IsHalted);
        Assert.False(rig.Model.DebugRequest);
        Assert.Empty(rig.Model.Violations);
    }

    [Theory]
    [MemberData(nameof(CpuRig.EveryFormatAndAdapter), MemberType = typeof(CpuRig))]
    public async Task Registers_GprSrbMsr(ModelFrameFormat format, AdapterKind kind)
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(format, kind);
        for (int i = 0; i < 10; i++)
            model.Cores[0].Gpr[i] = 0x1000u + (uint)i;

        model.Cores[0].Srb[0xA1] = 0xF0000;
        model.Cores[0].Msr[0xC0011006] = 0x0000_0001_0000_0004;

        for (uint i = 0; i < 10; i++)
            Assert.Equal(0x1000UL + i, await cpu.ReadGprByNumberAsync(i, Ct));

        await cpu.WriteGprByNumberAsync(FakeHdtCore.Rip, 0xE858, Ct);
        await cpu.WriteSrbAsync(0xE1, 0xF000, Ct);
        await cpu.WriteMsrAsync(0x10, 0x1122_3344_5566_7788, Ct);

        Assert.Equal(0xE858UL, model.Cores[0].Gpr[9]);
        Assert.Equal(0xF0000UL, await cpu.ReadSrbAsync(0xA1, Ct));
        Assert.Equal(0xF000UL, model.Cores[0].Srb[0xE1]);
        Assert.Equal(0x0000_0001_0000_0004UL, await cpu.ReadMsrAsync(0xC0011006, Ct));
        Assert.Equal(0x1122_3344_5566_7788UL, model.Cores[0].Msr[0x10]);
        Assert.Equal(0x1122_3344_5566_7788UL, await cpu.ReadMsrAsync(0x10, Ct));
        Assert.Empty(model.Violations);
    }

    [Theory]
    [MemberData(nameof(CpuRig.EveryFormatAndAdapter), MemberType = typeof(CpuRig))]
    public async Task Registers_GprBeyondTheX86Ones(ModelFrameFormat format, AdapterKind kind)
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(format, kind);
        model.Cores[0].Gpr[0x20] = 0x1234;                        // FPU_REG0_LOW of K7 in HDT 7

        Assert.Equal(0x1234UL, await cpu.ReadGprByNumberAsync(0x20, Ct));

        await cpu.WriteGprByNumberAsync(0x23, 0x037F, Ct);       // FPU CW, 32 bits

        Assert.Equal(0x037FUL, model.Cores[0].Gpr[0x23]);
        Assert.Empty(model.Violations);
    }

    [Theory]
    [MemberData(nameof(CpuRig.EveryFormatAndAdapter), MemberType = typeof(CpuRig))]
    public async Task Memory_ReadAndWrite_WithUnalignedEdges(ModelFrameFormat format, AdapterKind kind)
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(format, kind);
        byte[] reset = [0xEA, 0x5B, 0xE0, 0x00, 0xF0, 0x30, 0x34, 0x2F, 0x30, 0x34, 0x2F, 0x30, 0x32, 0x00, 0xFC, 0x00];
        model.WriteMemory(0xFFFF_FFF0, reset);

        Assert.Equal(reset, await cpu.ReadMemoryAsync(0xFFFF_FFF0, 16, ct: Ct));
        Assert.Equal(reset[3..14], await cpu.ReadMemoryAsync(0xFFFF_FFF3, 11, ct: Ct));

        byte[] pattern = [.. Enumerable.Range(1, 13).Select(i => (byte)(0x10 * i + i))];
        await cpu.WriteMemoryAsync(0x0007_FF01, pattern, ct: Ct);

        Assert.Equal(pattern, Enumerable.Range(0, 13).Select(i => model.Memory[0x0007_FF01UL + (ulong)i]));
        Assert.Equal(pattern, await cpu.ReadMemoryAsync(0x0007_FF01, 13, ct: Ct));
        Assert.Empty(model.Violations);
    }

    [Fact]
    public async Task Memory_LongBlocks_SplitIntoBatches()
    {
        var rig = await CpuRig.OpenAsync(AdapterKind.Ftdi, new FakeHdtCpuOptions { StartHalted = true });
        var cpu = rig.Cpu(options: new HdtCpuOptions { MemoryDwordsPerBatch = 7 });
        await cpu.HaltAsync(Ct);
        byte[] data = [.. Enumerable.Range(0, 1000).Select(i => (byte)i)];

        await cpu.WriteMemoryAsync(0x1000, data, ct: Ct);

        Assert.Equal(data, await cpu.ReadMemoryAsync(0x1000, data.Length, ct: Ct));
        Assert.Empty(rig.Model.Violations);
    }

    [Theory]
    [InlineData(AdapterKind.Fake)]
    [InlineData(AdapterKind.Ftdi)]
    public async Task Memory_OnASlowBus_SingleWorks_BlockFailsWithoutResending(AdapterKind kind)
    {
        var rig = await CpuRig.OpenAsync(kind, new FakeHdtCpuOptions { StartHalted = true, ReadBusyAnswers = 2 });
        var cpu = rig.Cpu();
        await cpu.HaltAsync(Ct);
        byte[] rom = [0xEA, 0x5B, 0xE0, 0x00, 0xF0, 0x30, 0x34, 0x2F];
        rig.Model.WriteMemory(0xFFFF_FFF0, rom);

        Assert.Equal(rom, await cpu.ReadMemoryAsync(0xFFFF_FFF0, 8, HdtMemoryAccess.Single, Ct));
        Assert.Empty(rig.Model.Violations);

        var error = await Assert.ThrowsAsync<HdtException>(() => cpu.ReadMemoryAsync(0xFFFF_FFF0, 8, ct: Ct).AsTask());

        Assert.Equal(HdtError.NotReady, error.Error);
        Assert.Equal(3, rig.Model.Commands.Count(c => c.Code == 0x1));   // two single reads and one block, none again
    }

    [Theory]
    [MemberData(nameof(CpuRig.EveryFormatAndAdapter), MemberType = typeof(CpuRig))]
    public async Task Ports_EveryWidth(ModelFrameFormat format, AdapterKind kind)
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(format, kind);
        var writes = new List<(ulong, int, ulong)>();
        model.IoRead = (port, bytes) => port == 0x64 ? 0x1CUL : 0xAABB_CCDDUL;
        model.IoWrite = (port, bytes, value) => writes.Add((port, bytes, value));

        Assert.Equal(0x1Cu, await cpu.ReadIoAsync(0x64, HdtIoWidth.Byte, Ct));
        Assert.Equal(0xCCDDu, await cpu.ReadIoAsync(0xCF8, HdtIoWidth.Word, Ct));
        Assert.Equal(0xAABB_CCDDu, await cpu.ReadIoAsync(0xCFC, HdtIoWidth.Dword, Ct));

        await cpu.WriteIoAsync(0x80, HdtIoWidth.Byte, 0x55, Ct);
        await cpu.WriteIoAsync(0xCF8, HdtIoWidth.Dword, 0x8000_0000, Ct);

        Assert.Equal([(0x80UL, 1, 0x55UL), (0xCF8UL, 4, 0x8000_0000UL)], writes);
        Assert.Empty(model.Violations);
    }

    [Theory]
    [InlineData(HdtIoWidth.Byte, 1, HdtReadKind.Io8, HdtCommandCode.WriteIo8)]
    [InlineData(HdtIoWidth.Word, 2, HdtReadKind.Io16, HdtCommandCode.WriteIo16)]
    [InlineData(HdtIoWidth.Dword, 4, HdtReadKind.Io32, HdtCommandCode.WriteIo32)]
    public void PortWidth_GoesAsItsReadKindAndWriteCode(HdtIoWidth width, int bytes, HdtReadKind read, HdtCommandCode write)
    {
        Assert.Equal(bytes, width.Bytes());
        Assert.Equal(width, HdtIoWidths.FromBytes(bytes));
        Assert.Equal(read, width.ToReadKind());
        Assert.Equal(write, width.ToWriteCode());
    }

    [Fact]
    public async Task APortWidthOutOfItsEnum_IsRefusedBeforeAnythingIsSent()
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(ModelFrameFormat.Frame38, AdapterKind.Fake);
        int before = model.Commands.Count;

        Assert.Throws<ArgumentOutOfRangeException>(() => HdtIoWidths.FromBytes(3));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cpu.ReadIoAsync(0x80, (HdtIoWidth)99, Ct).AsTask());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cpu.WriteIoAsync(0x80, (HdtIoWidth)99, 0, Ct).AsTask());

        Assert.Equal(before, model.Commands.Count);
    }

    [Theory]
    [MemberData(nameof(CpuRig.EveryFormatAndAdapter), MemberType = typeof(CpuRig))]
    public async Task Step_QuickAndSlow(ModelFrameFormat format, AdapterKind kind)
    {
        foreach (int reads in new[] { 0, 3 })
        {
            var rig = await CpuRig.OpenAsync(kind, new FakeHdtCpuOptions { Format = format, StartHalted = true, StepReads = reads });
            var cpu = rig.Cpu();
            await cpu.HaltAsync(Ct);
            rig.Model.Stepped = m => m.Cores[0].Gpr[FakeHdtCore.Rip] += 2;

            await cpu.StepAsync(Ct);
            await cpu.StepAsync(Ct);

            Assert.True(cpu.IsInHdt);
            Assert.Equal(4UL, await cpu.ReadGprByNumberAsync(FakeHdtCore.Rip, Ct));
            Assert.Empty(rig.Model.Violations);
        }
    }

    [Theory]
    [MemberData(nameof(CpuRig.EveryFormatAndAdapter), MemberType = typeof(CpuRig))]
    public async Task Resume_ThenHaltAgain(ModelFrameFormat format, AdapterKind kind)
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(format, kind);
        int? resumedWith = null;
        model.Resumed = (_, code) => resumedWith = code;

        Assert.True(await cpu.ResumeAsync(ct: Ct));

        Assert.Equal((int)HdtMiscCode.Resume, resumedWith);
        Assert.False(cpu.IsInHdt);
        Assert.False(model.IsHalted);

        await cpu.HaltAsync(Ct);

        Assert.True(cpu.IsInHdt);
        Assert.Empty(model.Violations);
    }

    [Theory]
    [InlineData(AdapterKind.Fake)]
    [InlineData(AdapterKind.Ftdi)]
    public async Task Resume_ThatStopsAtOnce_StaysInHdt(AdapterKind kind)
    {
        var rig = await CpuRig.OpenAsync(kind, new FakeHdtCpuOptions { StartHalted = true, HaltReads = 0 });
        var cpu = rig.Cpu(options: new HdtCpuOptions { ResumeConfirmTimeout = TimeSpan.FromMilliseconds(20) });
        await cpu.HaltAsync(Ct);
        rig.Model.SetDebugRequest(true);   // as a breakpoint right ahead would: the CPU halts before any read

        Assert.False(await cpu.ResumeAsync(ct: Ct));

        Assert.True(cpu.IsInHdt);
        Assert.Equal(0UL, await cpu.ReadGprByNumberAsync(0, Ct));
        Assert.Empty(rig.Model.Violations);
    }

    [Theory]
    [MemberData(nameof(CpuRig.EveryFormatAndAdapter), MemberType = typeof(CpuRig))]
    public async Task WbinvdAndFlushTlb_WaitUntilReady(ModelFrameFormat format, AdapterKind kind)
    {
        var rig = await CpuRig.OpenAsync(kind, new FakeHdtCpuOptions { Format = format, StartHalted = true, WbinvdBusyAnswers = 3 });
        var cpu = rig.Cpu();
        await cpu.HaltAsync(Ct);

        await cpu.MiscAsync(HdtMiscKind.Wbinvd, Ct);
        await cpu.MiscAsync(HdtMiscKind.FlushTlb, Ct);
        await cpu.MiscAsync(HdtMiscKind.ExitWait, Ct);

        Assert.True(await cpu.ResumeAsync(ct: Ct));
        Assert.Equal([0xF, 0xF, 0xF, 0xF], rig.Model.Commands.Select(c => (int)c.Code));
        Assert.Empty(rig.Model.Violations);
    }

    // each kind goes as the MISC code of its name; SINGLE_STEP belongs to no kind, it has an operation of its own
    [Fact]
    public void EveryMiscCode_HasOneKind_SingleStepItsOwn()
    {
        var pairs = Enum.GetValues<HdtResumeKind>().Select(k => (Name: k.ToString(), Code: k.ToMiscCode()))
            .Concat(Enum.GetValues<HdtResetKind>().Select(k => (Name: k.ToString(), Code: k.ToMiscCode())))
            .Concat(Enum.GetValues<HdtMiscKind>().Select(k => (Name: k.ToString(), Code: k.ToMiscCode())))
            .ToList();

        Assert.All(pairs, pair => Assert.Equal(pair.Name, pair.Code.ToString()));
        Assert.Equal(Enum.GetValues<HdtMiscCode>().Where(c => c != HdtMiscCode.SingleStep), pairs.Select(p => p.Code).Order());
    }

    [Fact]
    public void AMiscCode_ThatKeepsTheCpuHalted_TurnsBackIntoItsKind_NoOtherDoes()
    {
        foreach (var code in Enum.GetValues<HdtMiscCode>().Append((HdtMiscCode)11))
        {
            bool found = HdtMiscKinds.TryFromMiscCode(code, out var kind);

            Assert.Equal(code is HdtMiscCode.IcBkptSetup or HdtMiscCode.FlushTlb or HdtMiscCode.Wbinvd or HdtMiscCode.ExitWait, found);
            if (found)
                Assert.Equal(code, kind.ToMiscCode());
        }
    }

    [Fact]
    public async Task AKindOutOfItsEnum_IsRefusedBeforeAnythingIsSent()
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(ModelFrameFormat.Frame38, AdapterKind.Fake);
        int before = model.Commands.Count;

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cpu.ResumeAsync((HdtResumeKind)99, Ct).AsTask());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cpu.ResetCpuAsync((HdtResetKind)99, Ct).AsTask());
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => cpu.MiscAsync((HdtMiscKind)99, Ct).AsTask());

        Assert.Equal(before, model.Commands.Count);
    }

    [Theory]
    [InlineData(HdtResetKind.ResumeReset, AdapterKind.Fake)]
    [InlineData(HdtResetKind.ResumeInit, AdapterKind.Ftdi)]
    public async Task ResetCpu_HaltsAtTheResetVector(HdtResetKind reset, AdapterKind kind)
    {
        var (_, cpu, model) = await CpuRig.HaltedAsync(ModelFrameFormat.Frame38, kind);
        model.Cores[0].Gpr[FakeHdtCore.Rip] = 0xE858;
        int? resumedWith = null;
        model.Resumed = (_, code) => resumedWith = code;

        await cpu.ResetCpuAsync(reset, Ct);

        Assert.True(cpu.IsInHdt);
        Assert.True(model.IsHalted);
        Assert.False(model.DebugRequest);
        Assert.Equal(1, model.Resets);
        Assert.Null(resumedWith);
        Assert.Equal(FakeHdtCore.ResetRip, await cpu.ReadGprByNumberAsync(FakeHdtCore.Rip, Ct));
        Assert.Contains(model.Commands, c => c.Code == (int)HdtCommandCode.Misc && c.Value == (ulong)reset.ToMiscCode());
        Assert.Empty(model.Violations);
    }

    [Fact]
    public async Task ResetCpu_NeedsAHaltedCpu()
    {
        var rig = await CpuRig.OpenAsync(AdapterKind.Fake, new FakeHdtCpuOptions());
        var cpu = rig.Cpu();

        var error = await Assert.ThrowsAsync<HdtException>(() => cpu.ResetCpuAsync(HdtResetKind.ResumeInit, Ct).AsTask());

        Assert.Equal(HdtError.NotInHdt, error.Error);
        Assert.Empty(rig.Model.Commands);
        Assert.False(rig.Model.DebugRequest);
    }

    [Fact]
    public async Task ResetCpu_ThatNeverHalts_TimesOutAndReleasesTheRequest()
    {
        var rig = await CpuRig.OpenAsync(AdapterKind.Fake, new FakeHdtCpuOptions { StartHalted = true, HaltReads = int.MaxValue });
        var cpu = rig.Cpu(options: new HdtCpuOptions { CpuResetTimeout = TimeSpan.FromMilliseconds(30) });
        await cpu.HaltAsync(Ct);

        var error = await Assert.ThrowsAsync<HdtException>(() => cpu.ResetCpuAsync(HdtResetKind.ResumeReset, Ct).AsTask());

        Assert.Equal(HdtError.HaltTimeout, error.Error);
        Assert.False(rig.Model.DebugRequest);
        Assert.False(cpu.IsInHdt);
    }

    [Theory]
    [InlineData(AdapterKind.Fake, true)]
    [InlineData(AdapterKind.Fake, false)]
    [InlineData(AdapterKind.Ftdi, true)]
    [InlineData(AdapterKind.Ftdi, false)]
    public async Task ResetBoard_HaltsAtTheResetVector_FromRunningOrHalted(AdapterKind kind, bool halted)
    {
        var rig = await CpuRig.OpenAsync(kind, new FakeHdtCpuOptions { StartHalted = halted, HaltReads = 3 });
        var cpu = rig.Cpu(options: new HdtCpuOptions { BoardResetHold = TimeSpan.FromMilliseconds(1) });
        if (halted)
            await cpu.HaltAsync(Ct);

        rig.Model.Cores[0].Gpr[FakeHdtCore.Rip] = 0xE858;

        await cpu.ResetBoardAsync(Ct);

        Assert.True(cpu.IsInHdt);
        Assert.True(rig.Model.IsHalted);
        Assert.False(rig.Model.SystemReset);
        Assert.False(rig.Model.DebugRequest);
        Assert.Equal(1, rig.Model.Resets);
        Assert.Equal(FakeHdtCore.ResetRip, await cpu.ReadGprByNumberAsync(FakeHdtCore.Rip, Ct));
        Assert.Empty(rig.Model.Violations);
    }

    [Theory]
    [InlineData(AdapterKind.Fake)]
    [InlineData(AdapterKind.Ftdi)]
    public async Task ResetBoard_WithoutTheLine_IsRefusedBeforeAnythingIsSent(AdapterKind kind)
    {
        var rig = await CpuRig.OpenAsync(kind, new FakeHdtCpuOptions { StartHalted = true }, systemReset: false);
        var cpu = rig.Cpu();
        await cpu.HaltAsync(Ct);
        int before = rig.Model.Commands.Count;

        Assert.False(rig.Link.CanResetSystem);
        await Assert.ThrowsAsync<NotSupportedException>(() => cpu.ResetBoardAsync(Ct).AsTask());

        Assert.True(cpu.IsInHdt);
        Assert.False(rig.Model.DebugRequest);
        Assert.Equal(before, rig.Model.Commands.Count);
        Assert.Equal(0, rig.Model.Resets);
    }

    [Fact]
    public async Task ResetBoard_ThatNeverHalts_TimesOutAndReleasesBothLines()
    {
        var rig = await CpuRig.OpenAsync(AdapterKind.Fake, new FakeHdtCpuOptions { HaltReads = int.MaxValue });
        var cpu = rig.Cpu(options: new HdtCpuOptions
        {
            BoardResetHold = TimeSpan.FromMilliseconds(1),
            BoardResetTimeout = TimeSpan.FromMilliseconds(30),
        });

        var error = await Assert.ThrowsAsync<HdtException>(() => cpu.ResetBoardAsync(Ct).AsTask());

        Assert.Equal(HdtError.HaltTimeout, error.Error);
        Assert.False(rig.Model.SystemReset);
        Assert.False(rig.Model.DebugRequest);
        Assert.False(cpu.IsInHdt);
    }

    [Theory]
    [InlineData(ModelFrameFormat.Frame78, 4)]
    [InlineData(ModelFrameFormat.Frame80, 8)]
    public async Task Cores_OneOrAll(ModelFrameFormat format, int cores)
    {
        var rig = await CpuRig.OpenAsync(AdapterKind.Ftdi, new FakeHdtCpuOptions { Format = format, Cores = cores, StartHalted = true });
        var all = rig.Cpu();
        var third = rig.Cpu(cores: CoreSelection.Single(2));
        await all.HaltAsync(Ct);

        await all.WriteGprByNumberAsync(0, 0x77, Ct);
        await third.WriteGprByNumberAsync(0, 0x22, Ct);

        Assert.All(rig.Model.Cores, c => Assert.Equal(c.Number == 2 ? 0x22UL : 0x77UL, c.Gpr[0]));
        Assert.Equal(0x22UL, await third.ReadGprByNumberAsync(0, Ct));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Operations_NeedAHaltedCpu()
    {
        var rig = await CpuRig.OpenAsync(AdapterKind.Fake, new FakeHdtCpuOptions());
        var cpu = rig.Cpu();

        var error = await Assert.ThrowsAsync<HdtException>(() => cpu.ReadGprByNumberAsync(0, Ct).AsTask());

        Assert.Equal(HdtError.NotInHdt, error.Error);
        Assert.Empty(rig.Model.Commands);
    }

    [Theory]
    [InlineData(AdapterKind.Fake)]
    [InlineData(AdapterKind.Ftdi)]
    public async Task HaltTimeout_ReleasesTheRequest(AdapterKind kind)
    {
        var rig = await CpuRig.OpenAsync(kind, new FakeHdtCpuOptions { HaltReads = int.MaxValue });
        var cpu = rig.Cpu(options: new HdtCpuOptions { HaltTimeout = TimeSpan.FromMilliseconds(30) });

        var error = await Assert.ThrowsAsync<HdtException>(() => cpu.HaltAsync(Ct).AsTask());

        Assert.Equal(HdtError.HaltTimeout, error.Error);
        Assert.False(rig.Model.DebugRequest);
        Assert.False(cpu.IsInHdt);
    }
}
