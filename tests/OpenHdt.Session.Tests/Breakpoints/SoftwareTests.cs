using OpenHdt.Bits;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Hdt.Testing.Map;
using OpenHdt.Session.Breakpoints;

namespace OpenHdt.Session.Tests.Breakpoints;

/// <summary>
/// Software breakpoints: INT3 in memory only while the CPU runs. Paging is off, linear is physical; the model plays the
/// stop on INT3 by halting with rIP at it.
/// </summary>
public sealed class SoftwareTests
{
    private const uint At = 0x1000;
    private const byte Code = 0x90;
    private const byte Int3 = 0xCC;
    private const int SingleStep = 5;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Set_TriesTheByte_AndLeavesItAsItWas()
    {
        var rig = await OpenAsync();

        var point = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);

        Assert.Null(point.Slot);
        Assert.Equal(Code, rig.Model.Memory[At]);
        Assert.Equal(1UL, rig.Core.Msr[SessionRig.HdtCfg] & 1);
        Assert.Same(point, Assert.Single(rig.Session.Breakpoints.List));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Set_ByteThatDoesNotTakeInt3_IsRefused()
    {
        var rig = await OpenAsync();
        rig.Model.ReadOnlyMemory.Add(At);

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct));

        Assert.Empty(rig.Session.Breakpoints.List);
        Assert.Equal(0UL, rig.Core.Msr.GetValueOrDefault(SessionRig.HdtCfg) & 1);
    }

    [Fact]
    public async Task Set_WhereTheCpuReadsRom_IsRefused_WithoutTouchingMemory()
    {
        var rig = await OpenAsync();
        // fixed MTRRs on, F0000-F0FFF with RdDram clear: the CPU fetches its code there from ROM
        rig.Core.Msr[MemoryMapModel.DefType] = 0xC06;
        rig.Core.Msr[MemoryMapModel.SysCfg] = 1UL << 18 | 1UL << 20;
        rig.Core.Msr[MemoryMapModel.FixedMtrrs[9]] = 0x0E;

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, 0xF_0841, ct: Ct));

        Assert.Contains("RdDram", error.Message, StringComparison.Ordinal);
        Assert.Empty(rig.MemoryCommands());
        Assert.Empty(rig.Session.Breakpoints.List);
        Assert.Equal(0UL, rig.Core.Msr.GetValueOrDefault(SessionRig.HdtCfg) & 1);
    }

    [Fact]
    public async Task Set_AboveTopMem_IsRefused_WithoutTouchingMemory()
    {
        var rig = await OpenAsync();

        var error = await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, 0xFFFF_FFF0, ct: Ct));

        Assert.Contains("TOP_MEM", error.Message, StringComparison.Ordinal);
        Assert.Empty(rig.MemoryCommands());
    }

    [Fact]
    public async Task Set_WhileTheMtrrsAreOff_IsRefused()
    {
        var rig = await OpenAsync();
        rig.Core.Msr[MemoryMapModel.DefType] = 0;

        await Assert.ThrowsAsync<InvalidOperationException>(async () =>
            await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct));

        Assert.Empty(rig.MemoryCommands());
    }

    [Fact]
    public async Task Resume_ABreakpointNoLongerInDram_RefusesTheResume_TakesTheWrittenBack()
    {
        var rig = await OpenAsync();
        const uint high = 0x90_0000;
        rig.Model.Memory[high] = Code;
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, high, ct: Ct);
        bool resumed = false;
        rig.Model.Resumed = (_, _) => resumed = true;
        // the BIOS lowered TOP_MEM below the second breakpoint; an MSR write makes the session read the map again
        rig.Core.Msr[MemoryMapModel.TopMem] = 0x80_0000;
        await rig.Session.Registers.WriteMsrAsync("SMMMASKH/L", BitString.AllZeros(64), ct: Ct);

        await Assert.ThrowsAsync<InvalidOperationException>(async () => await rig.Session.Run.ResumeAsync(Ct));

        Assert.False(resumed);
        Assert.Equal(Code, rig.Model.Memory[At]);
        Assert.Equal(Code, rig.Model.Memory[high]);
        Assert.Equal(2, rig.Session.Breakpoints.List.Count);
    }

    [Fact]
    public async Task TheByteGoesBack_ByThePhysTypeOfItsInsertion_NotByTheMapAtTheStop()
    {
        var rig = await OpenAsync();
        // no variable MTRR and UC by default: DRAM uncached
        rig.Core.Msr[MemoryMapModel.DefType] = 0x800;
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);
        rig.Model.Resumed = (model, _) =>
        {
            // the program turned the memory write-back while it ran
            model.Cores[0].Msr[MemoryMapModel.DefType] = MemoryMapModel.DefTypeOnWb;
            model.Cores[0].Gpr[FakeHdtCore.Rip] = At;
            model.HaltAfter(5);
        };

        await rig.Session.Run.ResumeAsync(Ct);
        Assert.NotNull(await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct));

        Assert.Equal(Code, rig.Model.Memory[At]);
        Assert.Contains(0x040UL, rig.PhysTypeWrites());
        Assert.DoesNotContain(0x340UL, rig.PhysTypeWrites());
        Assert.Empty(rig.Model.Violations);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(4)]
    public async Task Set_LengthOtherThanOne_IsRefused(int length)
    {
        var rig = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, length, ct: Ct));
    }

    [Fact]
    public async Task Set_WithACondition_IsRefused()
    {
        var rig = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentException>(async () =>
            await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, 1, new ValueCondition(1), ct: Ct));
    }

    [Fact]
    public async Task MoreThanFour_NoSlotTaken()
    {
        var rig = await OpenAsync();
        for (uint i = 0; i < 6; i++)
            rig.Model.Memory[At + i] = Code;

        for (uint i = 0; i < 6; i++)
            await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At + i, ct: Ct);

        var hardware = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x2000, ct: Ct);

        Assert.Equal(7, rig.Session.Breakpoints.List.Count);
        Assert.Equal(0, hardware.Slot);
    }

    [Fact]
    public async Task Resume_WritesInt3_TheStopPutsTheByteBack_AndNamesTheBreakpoint()
    {
        var rig = await OpenAsync();
        var point = await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);
        byte? seen = null;
        rig.Model.Resumed = (model, _) =>
        {
            seen = model.Memory[At];
            model.Cores[0].Gpr[FakeHdtCore.Rip] = At;
            model.HaltAfter(5);
        };

        await rig.Session.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.Equal(Int3, seen);
        Assert.NotNull(stop);
        Assert.Same(point, stop.Hit);
        Assert.Equal(At, stop.At.Ip);
        Assert.Equal(1, point.Reported);
        Assert.Equal(Code, rig.Model.Memory[At]);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Resume_FromTheBreakpoint_StepsOverItFirst_ThenWritesInt3()
    {
        var rig = await OpenAsync();
        rig.Core.Gpr[FakeHdtCore.Rip] = At;
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);
        byte? underTheStep = null;
        rig.Model.Stepped = model =>
        {
            underTheStep = model.Memory[At];
            model.Cores[0].Gpr[FakeHdtCore.Rip] = At + 1;
        };
        int miscs = rig.Miscs().Count();

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(Code, underTheStep);
        Assert.Contains(SingleStep, rig.Miscs().Skip(miscs));
        Assert.Equal(Int3, rig.Model.Memory[At]);

        await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(Code, rig.Model.Memory[At]);
    }

    // the BIOS copied its ROM into shadow DRAM while the CPU ran: the stop leaves the new byte, the next run takes it
    [Fact]
    public async Task Stop_ProgramWroteOverInt3_KeepsWhatItWrote_TheNextRunTakesIt()
    {
        const byte Written = 0x55;
        var rig = await OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);
        rig.Model.Memory[At] = Written;

        await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(Written, rig.Model.Memory[At]);
        Assert.Single(rig.Session.Breakpoints.List);

        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(Int3, rig.Model.Memory[At]);

        await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(Written, rig.Model.Memory[At]);
    }

    [Fact]
    public async Task Halt_PutsTheBytesBack()
    {
        var rig = await OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);

        Assert.Equal(Int3, rig.Model.Memory[At]);

        await rig.Session.Run.HaltAsync(Ct);

        Assert.Equal(Code, rig.Model.Memory[At]);
        Assert.Null(rig.Session.Run.LastStop?.Hit);
    }

    [Fact]
    public async Task Clear_TheLastOfAnyKind_PutsHdtCfgBack()
    {
        var rig = await OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Execute, 0x2000, ct: Ct);

        Assert.True(await rig.Session.Breakpoints.ClearAsync(BreakpointKind.Software, At, Ct));
        Assert.Equal(1UL, rig.Core.Msr[SessionRig.HdtCfg] & 1);

        Assert.True(await rig.Session.Breakpoints.ClearAsync(BreakpointKind.Execute, 0x2000, Ct));
        Assert.Equal(0UL, rig.Core.Msr[SessionRig.HdtCfg] & 1);
        Assert.Empty(rig.Session.Breakpoints.List);
    }

    [Fact]
    public async Task Release_WhileRunning_TakesTheBytesOut_AndTheCpuRunsOn()
    {
        var rig = await OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);
        await rig.Session.Run.ResumeAsync(Ct);

        await rig.Session.ReleaseAsync(Ct);

        Assert.Equal(Code, rig.Model.Memory[At]);
        Assert.False(rig.Model.IsHalted);
        Assert.False(rig.Session.IsHeld);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Reset_ForgetsThem()
    {
        var rig = await OpenAsync();
        await rig.Session.Breakpoints.SetAsync(BreakpointKind.Software, At, ct: Ct);

        await rig.Session.Run.ResetBoardAsync(Ct);

        Assert.Empty(rig.Session.Breakpoints.List);
    }

    private static async Task<SessionRig> OpenAsync()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Model.Memory[At] = Code;

        return rig;
    }
}
