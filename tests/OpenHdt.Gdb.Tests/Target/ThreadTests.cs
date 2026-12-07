using System.Text;
using OpenHdt.Gdb.Target;
using OpenHdt.Hdt.Frames;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Breakpoints;
using OpenHdt.Session.Run;

namespace OpenHdt.Gdb.Tests.Target;

/// <summary>
/// The cores as threads of GDB: core n is thread n + 1; Hg picks the core of registers and memory; a step moves the core
/// of its thread, the others stand; a stop names the thread of its core.
/// </summary>
public sealed class ThreadTests
{
    private const uint Core1Mask = 0x2;
    private const int EipNumber = 8;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task K7_OneThread()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();

        Assert.Equal("m1", await rig.AskAsync("qfThreadInfo"));
        Assert.Equal("OK", await rig.AskAsync("T1"));
        Assert.Equal("E01", await rig.AskAsync("T2"));
        Assert.Equal("E01", await rig.AskAsync("Hg2"));
    }

    [Fact]
    public async Task TwoCores_TwoThreads_NamedByTheirCore()
    {
        await using var rig = await OpenAsync();

        Assert.Equal("m1,2", await rig.AskAsync("qfThreadInfo"));
        Assert.Equal("l", await rig.AskAsync("qsThreadInfo"));
        Assert.Equal("OK", await rig.AskAsync("T2"));
        Assert.Equal("E01", await rig.AskAsync("T3"));
        Assert.Equal(GdbHex.Of("core 1"), await rig.AskAsync("qThreadExtraInfo,2"));
        Assert.Equal("QC1", await rig.AskAsync("qC"));
    }

    [Fact]
    public async Task Hg2_RegistersAndMemoryOfCore1()
    {
        await using var rig = await OpenAsync();
        rig.Model.Cores[0].Gpr[FakeHdtCore.Rip] = 0x1000;
        rig.Model.Cores[1].Gpr[FakeHdtCore.Rip] = 0x2000;
        rig.Model.Cores[0].Msr[GdbRig.TopMem] = 0x4000_0000;
        rig.Model.Cores[1].Msr[GdbRig.TopMem] = 0x4000_0000;

        Assert.Equal("00100000", await rig.AskAsync($"p{EipNumber:x}"));

        Assert.Equal("OK", await rig.AskAsync("Hg2"));

        Assert.Equal("QC2", await rig.AskAsync("qC"));
        Assert.Equal("00200000", await rig.AskAsync($"p{EipNumber:x}"));

        int before = rig.Model.Commands.Count;
        await rig.AskAsync("m3000,4");

        Assert.All(rig.Model.Commands.Skip(before), command => Assert.Equal(Core1Mask, command.CoreMask));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Monitor_OfTheCoreOfTheCurrentThread()
    {
        await using var rig = await OpenAsync();
        rig.Model.Cores[1].Msr[GdbRig.TopMem] = 0x8000_0000;
        await rig.SendAsync("Hg2");

        var replies = (await rig.SendAsync("qRcmd," + GdbHex.Of("msr C001001A"))).Replies;

        Assert.Equal("core 1: MSR C001001A = 0000000080000000\n", Encoding.Latin1.GetString(GdbHex.Bytes(replies[0][1..])));
    }

    // GDB steps so by default (scheduler-locking off): the others would continue, but they stand
    [Fact]
    public async Task Step_OfThread2_OthersLetContinue_OnlyCore1Steps()
    {
        await using var rig = await OpenAsync();
        rig.Model.Cores[0].Gpr[FakeHdtCore.Rip] = 0x1000;

        Assert.Equal("T05thread:2;", await rig.AskAsync("vCont;s:2;c"));

        Assert.Equal(Core1Mask, rig.Model.StepMask);
        Assert.Equal(0x1000UL, rig.Model.Cores[0].Gpr[FakeHdtCore.Rip]);
        Assert.True(rig.Model.Cores[0].IsHalted);
        Assert.Equal("QC2", await rig.AskAsync("qC"));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Hc2_ThenS_StepsCore1()
    {
        await using var rig = await OpenAsync();

        Assert.Equal("OK", await rig.AskAsync("Hc2"));
        Assert.Equal("T05thread:2;", await rig.AskAsync("s"));

        Assert.Equal(Core1Mask, rig.Model.StepMask);
    }

    [Fact]
    public async Task Stop_OfCore1_NamesThread2_WhichBecomesCurrent_CtrlCKeepsIt()
    {
        await using var rig = await OpenAsync();
        var point = new Breakpoint(0, BreakpointKind.Execute, 0x2000, 1, null, CoreSelection.All);

        Assert.Equal("T05thread:2;hwbreak:;", rig.Target!.StopReply(new StopResult(new CodeAddress(0x10, 0x2000), point, 1)));
        Assert.Equal("QC2", await rig.AskAsync("qC"));
        Assert.Equal("T05thread:2;hwbreak:;", await rig.AskAsync("?"));
        Assert.Equal("T02thread:2;", rig.Target.Interrupted());
        Assert.Equal("T05thread:2;", rig.Target.StopReply(null));
    }

    [Fact]
    public async Task ResetToFirst_Thread1Again()
    {
        await using var rig = await OpenAsync();
        await rig.SendAsync("Hg2");

        rig.Threads!.ResetToFirst();

        Assert.Equal("QC1", await rig.AskAsync("qC"));
    }

    // as the server does at a connection: a halt by DBREQ#, so that a step is SINGLE_STEP
    private static async Task<GdbRig> OpenAsync()
    {
        var rig = new GdbRig(startHalted: false, cores: 2);
        await rig.OpenTargetAsync();
        await rig.Session!.Run.HaltAsync(Ct);

        return rig;
    }
}
