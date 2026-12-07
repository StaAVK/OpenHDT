using OpenHdt.Database.Model;

namespace OpenHdt.Database.Tests.Model;

/// <summary>Lookup by name within a space and the compound of a copy, on a small made-up set.</summary>
public sealed class RegisterSetContentTests
{
    private static readonly RegisterSetContent Registers = Set();

    [Fact]
    public void ANameIsLookedUpWithinItsSpace_IgnoringCase()
    {
        Assert.Equal(RegisterSpace.Gpr, Registers.Find(RegisterSpace.Gpr, "eax").Space);
        Assert.Equal(64, Registers.Find(RegisterSpace.Msr, "sys_cfg").Bits);
        Assert.Equal(32, Registers.Find(RegisterSpace.Srb, "SYS_CFG").Bits);
        Assert.Equal(0x0E1UL, Registers.Find(RegisterSpace.Srb, "cs sel").Address);
        Assert.Equal(0x20UL, Registers.Find(RegisterSpace.ApicLocal, "local apic id [20]").Address);
    }

    [Theory]
    [InlineData(RegisterSpace.Gpr, "XMM0")]          // a combination of the database, not a register
    [InlineData(RegisterSpace.Gpr, "Gpr:EAX")]       // there are no qualifiers
    [InlineData(RegisterSpace.Srb, "DR7")]           // a compound of the database, not an SRB
    [InlineData(RegisterSpace.Srb, "EAX")]
    [InlineData(RegisterSpace.Srb, "Local APIC ID [20]")]
    public void ANameOfAnotherSpaceIsNotFound(RegisterSpace space, string name)
    {
        var error = Assert.Throws<KeyNotFoundException>(() => Registers.Find(space, name));

        Assert.Equal($"no register {space}:{name}", error.Message);
        Assert.Null(Registers.FindOrDefault(space, name));
    }

    [Fact]
    public void ACopyHasTheCompoundThatWritesIt()
    {
        var cs = Registers.Find(RegisterSpace.Srb, "CS Sel");
        var csCopy = Registers.Find(RegisterSpace.Srb, "Emem CS Sel");

        Assert.Equal(["Emem CS Sel", "CS Sel"], Registers.CompoundOf(cs)?.Writes.Select(w => w.Name));
        Assert.Same(Registers.CompoundOf(cs), Registers.CompoundOf(csCopy));
        Assert.Equal(7, Registers.CompoundOf(Registers.Find(RegisterSpace.Srb, "SR DR7"))?.Misc);

        Assert.Null(Registers.CompoundOf(Registers.Find(RegisterSpace.Srb, "SR CR0")));
        Assert.Null(Registers.CompoundOf(Registers.Find(RegisterSpace.Gpr, "EAX")));
    }

    [Fact]
    public void ARegisterCopiedByTwoCompounds_IsRefused()
    {
        var cr0 = new RegisterEntry(RegisterSpace.Srb, 0x000, "SR CR0", 32, RegisterAccess.ReadWrite, null, null);
        var set = new RegisterSetContent([cr0], [], [],
            [
                new CompoundEntry("CR0", 32, RegisterAccess.ReadWrite, null, null, cr0, [cr0], null),
                new CompoundEntry("CR0 AGAIN", 32, RegisterAccess.ReadWrite, null, null, cr0, [cr0], null),
            ], []);

        var error = Assert.Throws<InvalidDataException>(() => set.CompoundOf(cr0));

        Assert.Contains("Srb:SR CR0 is a copy of CR0 and of CR0 AGAIN", error.Message);
    }

    [Fact]
    public void NamesOfOneSpaceDifferingOnlyInCase_AreRefused()
    {
        var set = new RegisterSetContent(
            [
                new RegisterEntry(RegisterSpace.Srb, 0x000, "SR CR0", 32, RegisterAccess.ReadWrite, null, null),
                new RegisterEntry(RegisterSpace.Srb, 0x001, "sr cr0", 32, RegisterAccess.ReadWrite, null, null),
            ], [], [], [], []);

        var error = Assert.Throws<InvalidDataException>(() => set.Find(RegisterSpace.Srb, "SR CR0"));

        Assert.Contains("differ only in case", error.Message);
    }

    private static RegisterSetContent Set()
    {
        RegisterEntry Of(RegisterSpace space, ulong address, string name, int bits = 32) =>
            new(space, address, name, bits, RegisterAccess.ReadWrite, null, null);

        var eax = Of(RegisterSpace.Gpr, 0x00, "EAX");
        var xmmLow = Of(RegisterSpace.Gpr, 0x40, "XMM0_LO", 64);
        var xmmHigh = Of(RegisterSpace.Gpr, 0x41, "XMM0_HI", 64);
        var cr0 = Of(RegisterSpace.Srb, 0x000, "SR CR0");
        var dr7 = Of(RegisterSpace.Srb, 0x006, "SR DR7");
        var cs = Of(RegisterSpace.Srb, 0x0E1, "CS Sel", 16);
        var csCopy = Of(RegisterSpace.Srb, 0x204, "Emem CS Sel", 16);
        var sysCfgSrb = Of(RegisterSpace.Srb, 0x111, "SYS_CFG");
        var sysCfgMsr = Of(RegisterSpace.Msr, 0xC001_0010, "SYS_CFG", 64);
        var apic = Of(RegisterSpace.ApicLocal, 0x20, "Local APIC ID [20]");

        return new RegisterSetContent(
            [eax, xmmLow, xmmHigh, cr0, dr7, cs, csCopy, sysCfgSrb, sysCfgMsr, apic],
            [],
            [new CombinationEntry("XMM0", 128, RegisterAccess.ReadWrite, null, null, [xmmHigh, xmmLow])],
            [
                new CompoundEntry("CS Sel", 16, RegisterAccess.ReadWrite, null, null, cs, [csCopy, cs], null),
                new CompoundEntry("DR7", 32, RegisterAccess.ReadWrite, null, null, dr7, [dr7], 7),
            ],
            []);
    }
}
