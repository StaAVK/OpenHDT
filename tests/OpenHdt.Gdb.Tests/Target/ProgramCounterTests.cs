using System.Text;
using OpenHdt.Gdb.Registers;
using OpenHdt.Gdb.Target;
using OpenHdt.Hdt.Testing.Cpu;

namespace OpenHdt.Gdb.Tests.Target;

/// <summary>eip as GDB sees it: CS base + rIP by the hidden part of CS, or rIP itself; the registers of CR0 and CS.</summary>
public sealed class ProgramCounterTests
{
    private const int Eip = 8;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RealMode_EipIsLinear()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.RealMode(0xF000, 0xE858);

        Assert.Equal(GdbHex.Register(0xF_E858, 4), await rig.AskAsync($"p{Eip:x}"));
        Assert.Equal(0xE858UL, rig.Core.Gpr[FakeHdtCore.Rip]);
    }

    // after a reset CS is F000 with the base FFFF0000: CS * 16 would give FFFF0, the CPU fetches FFFFFFF0
    [Fact]
    public async Task AfterAReset_TheBaseOfTheHiddenPart_NotCsTimes16()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.RealMode(0xF000, 0xFFF0);
        rig.Core.Srb[GdbRig.CsBase] = 0xFFFF_0000;

        Assert.Equal(GdbHex.Register(0xFFFF_FFF0, 4), await rig.AskAsync($"p{Eip:x}"));
    }

    [Fact]
    public async Task Raw_EipIsRip()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync(GdbPcMode.Raw);
        rig.RealMode(0xF000, 0xE858);

        Assert.Equal(GdbHex.Register(0xE858, 4), await rig.AskAsync($"p{Eip:x}"));
    }

    [Fact]
    public async Task Code64_NoBase()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.Core.Srb[GdbRig.CsBase] = 0x1000;
        rig.Core.Srb[GdbRig.CsAttributes] = 1 << 9;
        rig.Core.Gpr[FakeHdtCore.Rip] = 0x2000;

        Assert.Equal(GdbHex.Register(0x2000, 4), await rig.AskAsync($"p{Eip:x}"));
    }

    [Fact]
    public async Task WriteEip_TheOffsetInCs()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.RealMode(0xF000, 0xE858);

        Assert.Equal("OK", await rig.AskAsync($"P{Eip:x}={GdbHex.Register(0xF_E85E, 4)}"));

        Assert.Equal(0xE85EUL, rig.Core.Gpr[FakeHdtCore.Rip]);
    }

    [Fact]
    public async Task WriteEip_BelowTheBaseOrBeyondTheLimit_IsRefused()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.RealMode(0xF000, 0xE858);

        Assert.Equal("E01", await rig.AskAsync($"P{Eip:x}={GdbHex.Register(0xE_FFFF, 4)}"));
        Assert.Equal("E01", await rig.AskAsync($"P{Eip:x}={GdbHex.Register(0x10_0000, 4)}"));
        Assert.Equal(0xE858UL, rig.Core.Gpr[FakeHdtCore.Rip]);
    }

    // unreal mode: real mode with the limit of protected mode, the offset is not capped at FFFF
    [Fact]
    public async Task UnrealMode_AnOffsetAboveFfff_WithinTheLimit()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.RealMode(0x1000, 0);
        rig.Core.Srb[GdbRig.CsLimit] = 0xFFFF_FFFF;

        Assert.Equal("OK", await rig.AskAsync($"P{Eip:x}={GdbHex.Register(0x2_0000, 4)}"));

        Assert.Equal(0x1_0000UL, rig.Core.Gpr[FakeHdtCore.Rip]);
        Assert.Equal(GdbHex.Register(0x2_0000, 4), await rig.AskAsync($"p{Eip:x}"));
    }

    [Fact]
    public async Task ContinueAtAnAddress_IsLinearToo()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.RealMode(0xF000, 0xE858);

        Assert.Equal(GdbActionKind.Continue, (await rig.SendAsync("cfe900")).Kind);

        Assert.Equal(0xE900UL, rig.Core.Gpr[FakeHdtCore.Rip]);
    }

    [Fact]
    public async Task OneSnapshotPerStop_ANewOneAfterAStep()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.RealMode(0xF000, 0xE858);
        await rig.AskAsync($"p{Eip:x}");

        // a change the session did not make: the snapshot of this stop holds
        rig.Core.Srb[GdbRig.CsBase] = 0x2_0000;
        Assert.Equal(GdbHex.Register(0xF_E858, 4), await rig.AskAsync($"p{Eip:x}"));

        rig.Model.Stepped = model =>
        {
            var core = model.Cores[0];
            core.Srb[GdbRig.CsSelector] = 0x2000;
            core.Srb[GdbRig.CsBase] = 0x2_0000;
            core.Gpr[FakeHdtCore.Rip] = 0x10;
        };
        await rig.AskAsync("s");

        Assert.Equal(GdbHex.Register(0x2_0010, 4), await rig.AskAsync($"p{Eip:x}"));
    }

    [Fact]
    public async Task MonitorPc_SwitchesAndShowsTheRawState()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.RealMode(0xF000, 0xE858);

        string shown = Text((await rig.SendAsync("qRcmd," + GdbHex.Of("pc"))).Replies[0]);
        Assert.Equal("core 0; pc linear; CS:EIP = F000:0000E858; base 000F0000, limit 0000FFFF, D=0 L=0\n", shown);

        await rig.SendAsync("qRcmd," + GdbHex.Of("pc raw"));

        Assert.Equal(GdbPcMode.Raw, rig.Pc!.Mode);
        Assert.Equal(GdbHex.Register(0xE858, 4), await rig.AskAsync($"p{Eip:x}"));
    }

    [Fact]
    public async Task TheSegmentFeature_InG_AndReadOnly()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.RealMode(0xF000, 0xE858);
        rig.Core.Srb[GdbRig.Cr0] = 0x6000_0010;
        rig.Core.Srb[GdbRig.CsAttributes] = 0x0093;

        int cr0 = GdbRegisters.I386.All.ToList().FindIndex(r => r.Name == "cr0");
        string g = await rig.AskAsync("g");
        int at = GdbRegisters.I386.All.Take(cr0).Sum(r => r.Bytes) * 2;

        Assert.Equal(GdbHex.Register(0x6000_0010, 4) + GdbHex.Register(0xF_0000, 4) + GdbHex.Register(0xFFFF, 4) + GdbHex.Register(0x93, 2),
            g[at..]);
        Assert.Equal("E01", await rig.AskAsync($"P{cr0:x}={GdbHex.Register(0x11, 4)}"));
        Assert.Equal("OK", await rig.AskAsync($"P{cr0:x}={GdbHex.Register(0x6000_0010, 4)}"));
    }

    [Fact]
    public void TargetXml_TwoFeatures()
    {
        string xml = GdbRegisters.I386.Xml;

        Assert.Contains("<feature name=\"org.gnu.gdb.i386.core\">", xml, StringComparison.Ordinal);
        Assert.Contains("<feature name=\"org.openhdt.x86.segments\">", xml, StringComparison.Ordinal);
        Assert.Contains("<reg name=\"cs_attr\" bitsize=\"16\" type=\"uint16\"", xml, StringComparison.Ordinal);
        Assert.Equal(2, xml.Split("</feature>").Length - 1);
    }

    // the session finds a software breakpoint by CS base + rIP: GDB, given the linear PC, knows it as its own
    [Fact]
    public async Task RealMode_StopOnASoftwareBreakpoint_EipIsItsAddress()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.RealMode(0xF000, 0xE858);
        rig.Model.WriteMemory(0xF_E85C, [0x90]);
        Assert.Equal("OK", await rig.AskAsync("Z0,fe85c,1"));
        rig.Model.Resumed = (model, _) =>
        {
            model.Cores[0].Gpr[FakeHdtCore.Rip] = 0xE85C;
            model.HaltAfter(3);
        };

        await rig.SendAsync("c");
        await rig.Session!.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.Equal("T05thread:1;swbreak:;", rig.Target!.StopReply(stop));
        Assert.Equal(GdbHex.Register(0xF_E85C, 4), await rig.AskAsync($"p{Eip:x}"));
    }

    private static string Text(string outputPacket) => Encoding.Latin1.GetString(GdbHex.Bytes(outputPacket[1..]));
}
