using OpenHdt.Bits;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Jtag.Queue;

namespace OpenHdt.Hdt.Tests.Model;

/// <summary>The CPU model through the chain model and <c>FakeJtagAdapter</c>: the pipeline, lines, commands, formats.</summary>
public sealed class FakeHdtCpuTests
{
    private static readonly FakeHdtCpuOptions HaltedK7 = new() { StartHalted = true };

    [Fact]
    public async Task BoardFrames_ReadRip_AnswerComesInTheNextScan()
    {
        var rig = await ModelRig.OpenAsync(HaltedK7);
        rig.Cpu.Cores[0].Gpr[FakeHdtCore.Rip] = 0xE858;

        var answers = await rig.ScanAsync(BitString.Parse("38: 4A 02 00 00 00"), BitString.AllZeros(38));

        Assert.Equal(BitString.AllZeros(38), answers[0]);
        Assert.Equal(new HdtResponse(true, 0xE858, 0x01), rig.Codec.Unpack(answers[1]));
        Assert.Empty(rig.Cpu.Violations);
    }

    [Fact]
    public async Task Nop_KeepsTheLastAnswer()
    {
        var rig = await ModelRig.OpenAsync(HaltedK7);
        rig.Cpu.Cores[0].Gpr[0] = 0x1234;

        var answers = await rig.ScanAsync(rig.Frame(0x2, 0), rig.Nop(), rig.Nop());

        Assert.Equal(0x1234UL, rig.Codec.Unpack(answers[1]).Data);
        Assert.Equal(0x1234UL, rig.Codec.Unpack(answers[2]).Data);
        Assert.Single(rig.Cpu.Commands);
    }

    [Fact]
    public async Task CommandToARunningCpu_IsAViolation()
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions());

        var response = await rig.CommandAsync(0x2, 0);

        Assert.False(response.Ready);
        Assert.Single(rig.Cpu.Violations);
        Assert.False(rig.Cpu.Commands[0].Executed);
    }

    [Fact]
    public async Task DebugRequest_HaltsAfterTheGivenReads()
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions { HaltReads = 3 });

        await rig.SetRequestAsync(true);

        Assert.False(await rig.ReadReadyAsync());
        Assert.False(await rig.ReadReadyAsync());
        Assert.True(await rig.ReadReadyAsync());
        Assert.True(rig.Cpu.IsHalted);
    }

    [Fact]
    public async Task Resume_RunsUntilTheNextRequest()
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions { StartHalted = true, HaltReads = 1 });
        int? resumedWith = null;
        rig.Cpu.Resumed = (_, code) => resumedWith = code;

        await rig.CommandAsync(0xF, 6);

        Assert.Equal(6, resumedWith);
        Assert.False(await rig.ReadReadyAsync());

        await rig.SetRequestAsync(true);

        Assert.True(await rig.ReadReadyAsync());
    }

    [Fact]
    public async Task Resume_WithRequestStillAsserted_HaltsAgain()
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions { HaltReads = 2 });
        await rig.SetRequestAsync(true);
        while (!await rig.ReadReadyAsync())
        {
        }

        await rig.CommandAsync(0xF, 6);

        Assert.False(await rig.ReadReadyAsync());
        Assert.True(await rig.ReadReadyAsync());
    }

    [Fact]
    public async Task SingleStep_RunsForTheGivenReads_ThenHalts()
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions { StartHalted = true, StepReads = 2 });
        rig.Cpu.Stepped = cpu => cpu.Cores[0].Gpr[FakeHdtCore.Rip] += 2;

        await rig.CommandAsync(0xF, 5);

        Assert.False(await rig.ReadReadyAsync());
        Assert.False(await rig.ReadReadyAsync());
        Assert.True(await rig.ReadReadyAsync());
        Assert.Equal(2UL, rig.Cpu.Cores[0].Gpr[FakeHdtCore.Rip]);
    }

    [Fact]
    public async Task Wbinvd_IsBusyFirst_AndLosesACommandSentTooEarly()
    {
        var rig = await ModelRig.OpenAsync(HaltedK7);

        var answers = await rig.ScanAsync(rig.Frame(0xF, 9), rig.Nop(), rig.Nop());

        Assert.Equal(0x62u, answers[1].Slice(0, 8).ToUInt32());
        Assert.False(rig.Codec.Unpack(answers[1]).Ready);
        Assert.Equal(new HdtResponse(true, 9, 0x01), rig.Codec.Unpack(answers[2]));

        await rig.ScanAsync(rig.Frame(0xF, 9), rig.Frame(0xF, 6));

        Assert.Single(rig.Cpu.Violations);
        Assert.True(rig.Cpu.IsHalted);
    }

    [Fact]
    public async Task Msr_HighHalfGoesThroughSrb24C()
    {
        var rig = await ModelRig.OpenAsync(HaltedK7);
        rig.Cpu.Cores[0].Msr[0xC0011006] = 0x1122_3344_5566_7788;

        var low = await rig.CommandAsync(0x6, 0xC0011006);
        var high = await rig.CommandAsync(0x4, 0x24C);

        Assert.Equal(0x5566_7788UL, low.Data);
        Assert.Equal(0x1122_3344UL, high.Data);

        await rig.CommandAsync(0x1, 0x24C);
        await rig.CommandAsync(0x5, 0xAABB_CCDD);
        await rig.CommandAsync(0x1, 0x10);
        var echo = await rig.CommandAsync(0x7, 0x0102_0304);

        Assert.Equal(0x0102_0304UL, echo.Data);
        Assert.Equal(0xAABB_CCDD_0102_0304UL, rig.Cpu.Cores[0].Msr[0x10]);
        Assert.Empty(rig.Cpu.Violations);
    }

    [Fact]
    public async Task MemoryBlock_AddressAdvancesByADword()
    {
        var rig = await ModelRig.OpenAsync(HaltedK7);
        rig.Cpu.WriteMemory(0xFFFF_FFF0, [0xEA, 0x5B, 0xE0, 0x00, 0xF0, 0x30, 0x34, 0x2F]);

        await rig.CommandAsync(0x1, 0xFFFF_FFF0);
        var answers = await rig.ScanAsync(rig.Frame(0xE, 2), rig.Frame(0xE, 2), rig.Nop());

        Assert.Equal(0x00E0_5BEAUL, rig.Codec.Unpack(answers[1]).Data);
        Assert.Equal(0x2F34_30F0UL, rig.Codec.Unpack(answers[2]).Data);
    }

    [Fact]
    public async Task Ports_GoToTheHandlers()
    {
        var rig = await ModelRig.OpenAsync(HaltedK7);
        var writes = new List<(ulong, int, ulong)>();
        rig.Cpu.IoRead = (port, bytes) => port == 0x64 && bytes == 1 ? 0x1CUL : 0UL;
        rig.Cpu.IoWrite = (port, bytes, value) => writes.Add((port, bytes, value));

        await rig.CommandAsync(0x1, 0x64);
        var status = await rig.CommandAsync(0xE, 3);
        await rig.CommandAsync(0x1, 0x80);
        await rig.CommandAsync(0xB, 0x55);

        Assert.Equal(0x1CUL, status.Data);
        Assert.Equal([(0x80UL, 1, 0x55UL)], writes);
    }

    [Theory]
    [InlineData(ModelFrameFormat.Frame38)]
    [InlineData(ModelFrameFormat.Frame74)]
    [InlineData(ModelFrameFormat.Frame78)]
    [InlineData(ModelFrameFormat.Frame80)]
    public async Task EveryFormat_WritesAndReadsAGpr(ModelFrameFormat format)
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions { Format = format, StartHalted = true });
        ulong value = format == ModelFrameFormat.Frame38 ? 0xDEAD_BEEFUL : 0x0123_4567_89AB_CDEFUL;

        await rig.CommandAsync(0x1, 3);
        await rig.CommandAsync(0x3, value);
        var read = await rig.CommandAsync(0x2, 3);

        Assert.True(read.Ready);
        Assert.Equal(value, read.Data);
        Assert.Empty(rig.Cpu.Violations);
    }

    [Theory]
    [InlineData(ModelFrameFormat.Frame78, 4)]
    [InlineData(ModelFrameFormat.Frame80, 6)]
    public async Task Cores_SelectedOneOrAll(ModelFrameFormat format, int cores)
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions { Format = format, Cores = cores, StartHalted = true });

        await rig.CommandAsync(0x1, 0, CoreSelection.All);
        await rig.CommandAsync(0x3, 0x77, CoreSelection.All);
        await rig.CommandAsync(0x1, 0, CoreSelection.Single(2));
        await rig.CommandAsync(0x3, 0x22, CoreSelection.Single(2));

        Assert.All(rig.Cpu.Cores, c => Assert.Equal(c.Number == 2 ? 0x22UL : 0x77UL, c.Gpr[0]));
        Assert.Equal(0x22UL, (await rig.CommandAsync(0x2, 0, CoreSelection.Single(2))).Data);
        Assert.Equal(0x77UL, (await rig.CommandAsync(0x2, 0, CoreSelection.All)).Data);
    }

    [Fact]
    public async Task MissingCore_IsAViolation()
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions { Format = ModelFrameFormat.Frame80, Cores = 2, StartHalted = true });

        await rig.CommandAsync(0x2, 0, CoreSelection.Single(5));

        Assert.Single(rig.Cpu.Violations);
    }

    // core 1 runs, core 0 is in HDT: a read of core 1 is "not ready" and lost, then a read taken is answered [H]
    [Fact]
    public async Task ReadGprOfARunningCore_AnotherHalted_NotReady_NoViolation()
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions { Format = ModelFrameFormat.Frame78, Cores = 2, StartHalted = true });
        rig.Cpu.Cores[1].Gpr[8] = 0x46;
        rig.Cpu.LeaveHdt();
        rig.Cpu.HaltAfter(0, core: 0);

        var running = await rig.CommandAsync(0x2, 8, CoreSelection.Single(1));
        rig.Cpu.HaltAfter(0, core: 1);
        var halted = await rig.CommandAsync(0x2, 8, CoreSelection.Single(1));

        Assert.False(running.Ready);
        Assert.True(halted.Ready);
        Assert.Equal(0x46UL, halted.Data);
        Assert.Empty(rig.Cpu.Violations);
    }

    [Fact]
    public async Task AtomicBit_IsAViolation()
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions { Format = ModelFrameFormat.Frame78, StartHalted = true });
        var packed = rig.Frame(0x2, 0);
        var frame = BitString.Concat(packed.Slice(0, 9), BitString.AllOnes(1), packed.Slice(10, packed.Length - 10));   // bit 9: atomic

        await rig.ScanAsync(frame, rig.Nop());

        Assert.Contains("atomic", Assert.Single(rig.Cpu.Violations));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task HdtInstruction_HaltsARunningCpu_OnlyWhenTheOptionSaysSo(bool haltsOnHdtInstruction)
    {
        var rig = await ModelRig.OpenAsync(new FakeHdtCpuOptions { HaltsOnHdtInstruction = haltsOnHdtInstruction });

        Assert.Equal(haltsOnHdtInstruction, rig.Cpu.IsHalted);
        Assert.Empty(rig.Cpu.Violations);
    }

    [Fact]
    public async Task OtherInstruction_DoesNotHaltTheCpu()
    {
        var rig = new ModelRig(new FakeHdtCpuOptions { HaltsOnHdtInstruction = true });
        await rig.Adapter.OpenAsync(TestContext.Current.CancellationToken);

        await rig.SelectAsync(0x1F);

        Assert.False(rig.Cpu.IsHalted);
    }

    [Fact]
    public void LeaveHdt_TheCpuRuns_AndAnswersNothing()
    {
        var cpu = new FakeHdtCpu(HaltedK7);

        cpu.LeaveHdt();

        Assert.False(cpu.IsHalted);
        Assert.False(cpu.ReadDebugReady());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void HaltAfter_HaltsAfterThatManyReadsOfDbrdy(int reads)
    {
        var cpu = new FakeHdtCpu();

        cpu.HaltAfter(reads);

        for (int i = 1; i < reads; i++)
            Assert.False(cpu.ReadDebugReady());

        Assert.True(cpu.ReadDebugReady());
    }
}
