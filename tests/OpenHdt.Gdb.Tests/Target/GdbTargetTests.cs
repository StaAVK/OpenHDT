using System.Text;
using OpenHdt.Gdb.Registers;
using OpenHdt.Gdb.Target;
using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Breakpoints;

namespace OpenHdt.Gdb.Tests.Target;

/// <summary>The packets of GDB over a session on the model. Paging is off: linear is physical.</summary>
public sealed class GdbTargetTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task QSupported_OffersWhatTheServerDoes()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();

        string reply = await rig.AskAsync("qSupported:multiprocess+;swbreak+;hwbreak+");

        Assert.Contains("PacketSize=4000", reply, StringComparison.Ordinal);
        Assert.Contains("qXfer:features:read+", reply, StringComparison.Ordinal);
        Assert.Contains("swbreak+", reply, StringComparison.Ordinal);
        Assert.Equal(GdbActionKind.NoAck, (await rig.SendAsync("QStartNoAckMode")).Kind);
    }

    [Fact]
    public async Task TargetXml_InPieces_IsTheWholeDescription()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();

        var xml = new StringBuilder();
        while (true)
        {
            string reply = await rig.AskAsync($"qXfer:features:read:target.xml:{xml.Length:x},100");
            xml.Append(reply[1..]);
            if (reply[0] == 'l')
                break;

            Assert.Equal('m', reply[0]);
        }

        Assert.Equal(GdbRegisters.I386.Xml, xml.ToString());
        Assert.Contains("<architecture>i8086</architecture>", xml.ToString(), StringComparison.Ordinal);
        Assert.Equal("E00", await rig.AskAsync("qXfer:features:read:other.xml:0,100"));
    }

    [Fact]
    public async Task G_TheLow32BitsAndTheSelectors_FpuUnavailable()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.Core.Gpr[0] = 0x1122_3344;
        rig.Core.Gpr[FakeHdtCore.Rip] = 0xFFF0;
        rig.Core.Srb[GdbRig.CsSelector] = 0xF000;

        string g = await rig.AskAsync("g");

        Assert.StartsWith("44332211", g, StringComparison.Ordinal);
        Assert.Equal("f0ff0000", g.Substring(8 * 8, 8));
        Assert.Equal("00f00000", g.Substring(10 * 8, 8));
        int fpu = 16 * 8;
        Assert.Equal(new string('x', 20), g.Substring(fpu, 20));
        Assert.Equal(GdbRegisters.I386.All.Sum(r => r.Bytes) * 2, g.Length);
        Assert.Equal("00f00000", await rig.AskAsync("pa"));
    }

    [Fact]
    public async Task P_AGpr_IsWritten_ASelectorIsRefused()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();

        Assert.Equal("OK", await rig.AskAsync("P0=78563412"));
        Assert.Equal(0x1234_5678UL, rig.Core.Gpr[0]);

        Assert.Equal("E01", await rig.AskAsync("Pa=08000000"));
        Assert.Equal("OK", await rig.AskAsync($"Pa={GdbHex.Register(rig.Core.Srb.GetValueOrDefault(GdbRig.CsSelector), 4)}"));
    }

    [Fact]
    public async Task BigG_OnlyWhatDiffers_IsWritten()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        string g = await rig.AskAsync("g");

        string changed = "efbeadde" + g[8..];
        Assert.Equal("OK", await rig.AskAsync("G" + changed));

        Assert.Equal(0xDEAD_BEEFUL, rig.Core.Gpr[0]);
    }

    [Fact]
    public async Task Memory_ReadWriteAndBinary()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.Core.Msr[GdbRig.TopMem] = 0x1000_0000;
        rig.Model.WriteMemory(0x2000, [0x90, 0xCC, 0xEB, 0xFE]);

        Assert.Equal("90ccebfe", await rig.AskAsync("m2000,4"));
        Assert.Equal("OK", await rig.AskAsync("M2000,2:0102"));
        Assert.Equal(0xFEEB_0201UL, rig.Model.ReadMemory(0x2000, 4));

        var x = Encoding.Latin1.GetBytes("X2000,2:").Concat(new byte[] { (byte)'#', 0x7D }).ToArray();
        await rig.Target!.HandleAsync(x, Ct);
        Assert.Equal(0x7D23UL, rig.Model.ReadMemory(0x2000, 2));
    }

    // TOP_MEM counts in 8 MiB: below it DRAM write-back, from it up the I/O side uncached, page by page
    [Fact]
    public async Task Memory_Auto_ByTheMap_DramWriteBackBelowTopMem_IoAbove()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.Core.Msr[GdbRig.TopMem] = 0x80_0000;
        int before = rig.PhysTypeWrites().Count();

        await rig.AskAsync("m7ffffc,8");

        var writes = rig.PhysTypeWrites().Skip(before).ToArray();
        Assert.Contains(0x340UL, writes);
        Assert.Contains(0x000UL, writes);
        Assert.DoesNotContain(0x040UL, writes);
    }

    [Fact]
    public async Task Memory_MemtypeUc_EverythingUncached()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.Core.Msr[GdbRig.TopMem] = 0x10_0000;
        await rig.SendAsync("qRcmd," + GdbHex.Of("memtype uc"));
        int before = rig.PhysTypeWrites().Count();

        await rig.AskAsync("m1000,4");

        Assert.DoesNotContain(0x340UL, rig.PhysTypeWrites().Skip(before));
        Assert.Equal(GdbMemoryMode.Uc, rig.Memory!.Mode);
    }

    [Fact]
    public async Task Memory_MemtypeIo_TheIoSideUncached()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        await rig.SendAsync("qRcmd," + GdbHex.Of("memtype io"));
        // the register holds DRAM + WB, as on the bench: the read has to switch it
        rig.Core.Srb[GdbRig.PhysType] = 0x340;
        int before = rig.PhysTypeWrites().Count();

        await rig.AskAsync("mffff0,4");

        // to the I/O side + UC for the read, then DRAM + WB back
        Assert.Equal([0x000UL, 0x340UL], rig.PhysTypeWrites().Skip(before));
        Assert.Equal(GdbMemoryMode.Io, rig.Memory!.Mode);
    }

    [Fact]
    public async Task Z_KindsOfBreakpoints()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.Model.WriteMemory(0x2000, [0x90]);

        Assert.Equal("OK", await rig.AskAsync("Z0,2000,1"));
        Assert.Equal("OK", await rig.AskAsync("Z1,3000,1"));
        Assert.Equal("OK", await rig.AskAsync("Z2,46c,4"));
        Assert.Equal("", await rig.AskAsync("Z3,46c,4"));
        Assert.Equal("OK", await rig.AskAsync("Z4,500,2"));

        var kinds = rig.Session!.Breakpoints.List.Select(b => (b.Kind, b.Address, b.Length)).ToArray();
        Assert.Contains((BreakpointKind.Software, 0x2000u, 1), kinds);
        Assert.Contains((BreakpointKind.Execute, 0x3000u, 1), kinds);
        Assert.Contains((BreakpointKind.Write, 0x46Cu, 4), kinds);
        Assert.Contains((BreakpointKind.Access, 0x500u, 2), kinds);

        Assert.Equal("OK", await rig.AskAsync("z0,2000,1"));
        Assert.DoesNotContain(rig.Session.Breakpoints.List, b => b.Kind == BreakpointKind.Software);
    }

    [Fact]
    public async Task Z0_OnRom_IsAnError()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.Model.ReadOnlyMemory.Add(0x2000);

        Assert.Equal("E03", await rig.AskAsync("Z0,2000,1"));
        Assert.NotEmpty(rig.Log);
    }

    [Fact]
    public async Task Continue_ThenTheStopOnASoftwareBreakpoint_IsSwbreak()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.Model.WriteMemory(0x2000, [0x90]);
        await rig.AskAsync("Z0,2000,1");
        rig.Model.Resumed = (model, _) =>
        {
            model.Cores[0].Gpr[FakeHdtCore.Rip] = 0x2000;
            model.HaltAfter(3);
        };

        Assert.Equal(GdbActionKind.Continue, (await rig.SendAsync("c")).Kind);
        await rig.Session!.Run.ResumeAsync(Ct);
        var stop = await rig.Session.Run.WaitStoppedAsync(TimeSpan.FromSeconds(5), Ct);

        Assert.Equal("T05thread:1;swbreak:;", rig.Target!.StopReply(stop));
        Assert.Equal("T05thread:1;swbreak:;", await rig.AskAsync("?"));
    }

    [Fact]
    public async Task Continue_WithAnAddress_WritesEip()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();

        Assert.Equal(GdbActionKind.Continue, (await rig.SendAsync("c1234")).Kind);
        Assert.Equal(0x1234UL, rig.Core.Gpr[FakeHdtCore.Rip]);
    }

    [Fact]
    public async Task Step_IsT05()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.Model.Stepped = model => model.Cores[0].Gpr[FakeHdtCore.Rip] += 1;

        Assert.Equal("T05thread:1;", await rig.AskAsync("s"));
        Assert.Equal(1UL, rig.Core.Gpr[FakeHdtCore.Rip]);
        Assert.Equal("T05thread:1;", await rig.AskAsync("vCont;s:1"));
        Assert.Equal("vCont;c;C;s;S", await rig.AskAsync("vCont?"));
    }

    [Fact]
    public async Task Monitor_HelpAndMsr_AsOutputThenOk()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();
        rig.Core.Msr[GdbRig.TopMem] = 0x4000_0000;

        var replies = (await rig.SendAsync("qRcmd," + GdbHex.Of("msr C001001A"))).Replies;

        Assert.Equal("OK", replies[^1]);
        Assert.Equal("core 0: MSR C001001A = 0000000040000000\n", Encoding.Latin1.GetString(GdbHex.Bytes(replies[0][1..])));

        var help = (await rig.SendAsync("qRcmd," + GdbHex.Of("help"))).Replies;
        Assert.True(help.Count > 2);

        var bad = (await rig.SendAsync("qRcmd," + GdbHex.Of("memtype nope"))).Replies;
        Assert.StartsWith("error:", Encoding.Latin1.GetString(GdbHex.Bytes(bad[0][1..])), StringComparison.Ordinal);
    }

    [Fact]
    public async Task OneThread_AndUnknownPackets()
    {
        await using var rig = new GdbRig();
        await rig.OpenTargetAsync();

        Assert.Equal("QC1", await rig.AskAsync("qC"));
        Assert.Equal("m1", await rig.AskAsync("qfThreadInfo"));
        Assert.Equal("l", await rig.AskAsync("qsThreadInfo"));
        Assert.Equal("OK", await rig.AskAsync("Hg0"));
        Assert.Equal("1", await rig.AskAsync("qAttached"));
        Assert.Equal("", await rig.AskAsync("vMustReplyEmpty"));
        Assert.Equal("", await rig.AskAsync("qTStatus"));
        Assert.Equal(GdbActionKind.Detach, (await rig.SendAsync("D")).Kind);
        Assert.Equal(GdbActionKind.Kill, (await rig.SendAsync("k")).Kind);
    }
}
