using OpenHdt.Hdt.Errors;
using OpenHdt.Session.Mode;

namespace OpenHdt.Python.Tests;

/// <summary>
/// The synchronous session of Python scripts over a modelled K7: simple types at the border, values wider than
/// 64 bits as hex, the words of MCP, exceptions of the session as they are.
/// </summary>
public sealed class ScriptSessionTests
{
    [Fact]
    public void NothingIsOpenedBeforeTheFirstCall_ReleaseThenDoesNothing()
    {
        using var rig = new ScriptRig();

        rig.Script.Release();

        Assert.False(rig.Script.IsHeld);
        Assert.Equal(0, rig.Adapters);
    }

    [Fact]
    public void TheFirstCallOpens_ReleaseLetsGo_TheNextCallTakesItAgain()
    {
        using var rig = new ScriptRig();

        Assert.Equal(0x006A_0003u, rig.Script.Idcode);
        Assert.Equal("K7", rig.Script.GenerationName);
        Assert.Equal("Made-up K7", rig.Script.CpuName);
        Assert.True(rig.Script.IsHeld);

        rig.Script.Release();
        Assert.False(rig.Script.IsHeld);
        Assert.Equal("halted", rig.Script.State());
        Assert.Equal(2, rig.Adapters);
    }

    [Fact]
    public void Dispose_LetsTheAdapterGo()
    {
        var rig = new ScriptRig();
        rig.Script.Acquire();

        rig.Dispose();

        Assert.False(rig.Script.IsHeld);
    }

    [Fact]
    public void Run_HaltResumeWaitStep()
    {
        using var rig = new ScriptRig(startHalted: false);

        Assert.Equal("running", rig.Script.State());
        var halt = rig.Script.Halt();
        Assert.True(halt.WasRunning);
        Assert.Null(halt.Slot);
        rig.Script.Step(3);
        rig.Script.Resume();
        Assert.Null(rig.Script.WaitStopped(1));
        Assert.False(rig.Script.Halt().LeftHdt);
        Assert.Equal(CpuOperatingMode.Real, rig.Script.Mode().Mode);
    }

    // a K7: one core; a core it does not have is the error of the session, as it is
    [Fact]
    public void Cores_OneOnK7_Core1IsRefused_ABreakpointIsOnEveryCore()
    {
        using var rig = new ScriptRig();

        Assert.Equal(1, rig.Script.CoreCount());
        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Script.ReadGprByName("rAX", core: 1));
        Assert.Null(rig.Script.Halt().Core);
        Assert.Null(rig.Script.SetBreakpoint("execute", 0xF_E858).Core);
        Assert.Equal(0, rig.Script.SetBreakpoint("execute", 0xF_E860, core: 0).Core);
    }

    [Fact]
    public void Reset_WordsOfMcp_AnUnknownOneIsRefused()
    {
        using var rig = new ScriptRig();

        rig.Script.ResetCpu("HARDWARE");

        Assert.Equal(0xFFF0UL, rig.Script.Halt().At.Ip);
        Assert.Throws<ArgumentException>(() => rig.Script.ResetCpu("cold"));
    }

    [Fact]
    public void Registers_ByKindAndName_HexAtTheWidth()
    {
        using var rig = new ScriptRig();
        rig.Core.Msr[ScriptRig.SysCfg] = 0x6_0600;

        rig.Script.WriteGprByName("rAX", "beef");

        Assert.Equal(0xBEEFUL, rig.Core.Gpr[ScriptRig.Eax]);
        Assert.Equal("0000BEEF", rig.Script.ReadGprByName("rax"));
        Assert.Equal("0000000000060600", rig.Script.ReadMsrByName("SYS_CFG"));
    }

    // a value of a script has as many digits as it needs: the service adds zeros up to the register
    [Fact]
    public void Registers_AShortValueOfAWideRegister()
    {
        using var rig = new ScriptRig();

        rig.Script.WriteMsrByName("SYS_CFG", "0000_0001");

        Assert.Equal(1UL, rig.Core.Msr[ScriptRig.SysCfg]);
    }

    [Fact]
    public void Registers_TheExceptionsOfTheSessionGoThroughAsTheyAre()
    {
        using var rig = new ScriptRig();

        Assert.Throws<KeyNotFoundException>(() => rig.Script.ReadGprByName("NOPE"));
        Assert.Throws<KeyNotFoundException>(() => rig.Script.ReadSrbByName("Compound:CS Sel"));
        Assert.Throws<FormatException>(() => rig.Script.WriteGprByName("rAX", "xyz"));
        Assert.Throws<ArgumentException>(() => rig.Script.WriteGprByName("rAX", "1_0000_0000"));
    }

    [Fact]
    public void ARunningCpu_HdtExceptionAsItIs()
    {
        using var rig = new ScriptRig(startHalted: false);

        var error = Assert.Throws<HdtException>(() => rig.Script.ReadGprByName("rAX"));

        Assert.Equal(HdtError.NotInHdt, error.Error);
    }

    [Fact]
    public void WriteSrb_AllCopies_EveryCopyOfTheSrb()
    {
        using var rig = new ScriptRig();

        rig.Script.WriteSrbByName("CS Sel", "F000");
        Assert.Equal((false, 0xF000UL), (rig.Core.Srb.ContainsKey(0x204), rig.Core.Srb[0x0E1]));

        rig.Script.WriteSrbByName("CS Sel", "E000", allCopies: true);
        Assert.Equal((0xE000UL, 0xE000UL), (rig.Core.Srb[0x204], rig.Core.Srb[0x0E1]));
    }

    [Fact]
    public void Memory_PhysicalAndLinearInRealMode_Bytes()
    {
        using var rig = new ScriptRig();

        rig.Script.WritePhysical(0x2000, [0x90, 0xCC]);

        Assert.Equal(new byte[] { 0x90, 0xCC }, rig.Script.ReadLinear(0x2000, 2));
        Assert.Equal(0x2000UL, rig.Script.Translate(0x2000).Physical);
        Assert.Throws<ArgumentException>(() => rig.Script.ReadPhysical(0, 1, "isa", "uc"));
    }

    [Fact]
    public void Memory_WithoutDestAndCache_ByTheMap_OneWithoutTheOther_Refused()
    {
        using var rig = new ScriptRig();
        rig.Model.WriteMemory(0xFFFF_FFF0, [0xEA, 0x5B]);

        Assert.Equal(new byte[] { 0xEA, 0x5B }, rig.Script.ReadPhysical(0xFFFF_FFF0, 2));
        // PHYS_TYPE stays 0, the I/O side uncached: a cached read of the ROM would set 0x340
        Assert.DoesNotContain(rig.Model.Commands, c => c.Code == 0x5 && c.Value == 0x340);

        Assert.Throws<ArgumentException>(() => rig.Script.ReadPhysical(0x1000, 1, "dram"));
        Assert.Throws<ArgumentException>(() => rig.Script.ReadPhysical(0x1000, 1, cache: "wb"));
    }

    [Fact]
    public void Breakpoints_A64BitAddress_K7RefusesIt()
    {
        using var rig = new ScriptRig();

        Assert.Throws<ArgumentOutOfRangeException>(() => rig.Script.SetBreakpoint("execute", 0xFFFF_FFFF_B1B6_1C74));
        Assert.Empty(rig.Script.Breakpoints());
    }

    [Fact]
    public void Breakpoints_SetConditionListClear()
    {
        using var rig = new ScriptRig();

        var point = rig.Script.SetConditionalBreakpoint("write", 0x46C, 4, 0x12, 0xFF, notEqual: true);
        rig.Script.SetBreakpoint("execute", 0xF_E858);

        Assert.Equal((0, "write", true, 0x12u, 0xFFu, true), (point.Slot, point.Kind, point.HasCondition, point.Value, point.Mask, point.NotEqual));
        Assert.Equal(["write", "execute"], rig.Script.Breakpoints().Select(b => b.Kind));
        Assert.True(rig.Script.ClearBreakpoint("Write", 0x46C));
        rig.Script.ClearAllBreakpoints();
        Assert.Empty(rig.Script.Breakpoints());
    }

    [Fact]
    public void Breakpoints_Software_NoSlot()
    {
        using var rig = new ScriptRig();

        var point = rig.Script.SetBreakpoint("software", 0x1000);

        Assert.Equal((null, "software", 0x1000u), (point.Slot, point.Kind, point.Address));
        Assert.True(rig.Script.ClearBreakpoint("software", 0x1000));
    }

    [Fact]
    public void Pci_ARangeAndTheWholeSpace_WriteBytes()
    {
        using var rig = new ScriptRig();
        var bytes = rig.Pci.Add(0, 1, 0);

        Assert.Equal(bytes[4..6], rig.Script.PciRead(0, 1, 0, 4, 2));
        Assert.Equal(bytes, rig.Script.PciRead(0, 1, 0));

        rig.Script.PciWrite(0, 1, 0, 0x04, [0x07, 0x01]);
        Assert.Equal(0x0107, BitConverter.ToUInt16(bytes, 0x04));
    }

    [Fact]
    public void CacheArrays_ListWriteRead_HexPaddedToTheElement()
    {
        using var rig = new ScriptRig();

        var array = Assert.Single(rig.Script.CacheArrays());
        rig.Script.CacheWrite(ScriptRig.TagArray, 1, 0x1A5, 0, "F_DC00_0004");

        Assert.Equal((2, 512, 64), (array.Ways, array.Indexes, array.DataBits));
        Assert.Equal("0000000FDC000004", rig.Script.CacheRead(ScriptRig.TagArray, 1, 0x1A5));
    }

    [Fact]
    public void ByNumber_GprMsrIo()
    {
        using var rig = new ScriptRig();
        rig.Model.IoRead = (port, bytes) => port == 0x80 ? 0x5AUL : 0xFFUL;

        rig.Script.WriteGprByNumber(0, 0x1234);
        rig.Script.WriteMsrByNumber(ScriptRig.SysCfg, 0x1_0000_0000);

        Assert.Equal(0x1234UL, rig.Script.ReadGprByNumber(0));
        Assert.Equal(0x1_0000_0000UL, rig.Script.ReadMsrByNumber(ScriptRig.SysCfg));
        Assert.Equal(0x5Au, rig.Script.ReadIo(0x80));
    }
}
