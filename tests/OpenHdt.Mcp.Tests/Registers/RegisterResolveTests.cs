using OpenHdt.Database.Model;
using OpenHdt.Mcp.Registers;

namespace OpenHdt.Mcp.Tests.Registers;

/// <summary>The register names of MCP, <c>Kind:Name</c> or a bare name of one kind, on a small made-up set.</summary>
public sealed class RegisterResolveTests
{
    private static readonly RegisterSetContent Registers = Set();

    [Theory]
    [InlineData("eax", "Gpr:EAX")]
    [InlineData("Msr:sys_cfg", "Msr:SYS_CFG")]
    [InlineData(" srb : SYS_CFG ", "Srb:SYS_CFG")]
    [InlineData("cs sel", "Srb:CS Sel")]
    public void KindAndNameOrABareNameOfOneKind(string text, string expected)
    {
        Assert.Equal(expected, RegisterNames.Resolve(Registers, text).ToString());
    }

    [Fact]
    public void ABareNameOfSeveralKinds_ListsThem()
    {
        var error = Assert.Throws<ArgumentException>(() => RegisterNames.Resolve(Registers, "SYS_CFG"));

        Assert.Equal("SYS_CFG is in several kinds, name one: Srb:SYS_CFG, Msr:SYS_CFG", error.Message);
    }

    [Theory]
    [InlineData("NOPE")]
    [InlineData("Msr:EAX")]
    [InlineData("Local APIC ID [20]")]
    [InlineData("ApicLocal:Local APIC ID [20]")]
    [InlineData("Compound:CS Sel")]
    [InlineData("XMM0")]
    public void AMissingName_PointsToTheSearch(string text)
    {
        var error = Assert.Throws<KeyNotFoundException>(() => RegisterNames.Resolve(Registers, text));

        Assert.Equal($"no register {text}; look it up with search_registers", error.Message);
    }

    [Fact]
    public void AnEmptyName_IsRefused()
    {
        Assert.Throws<ArgumentException>(() => RegisterNames.Resolve(Registers, "  "));
    }

    private static RegisterSetContent Set()
    {
        RegisterEntry Of(RegisterSpace space, ulong address, string name, int bits = 32) =>
            new(space, address, name, bits, RegisterAccess.ReadWrite, null, null);

        var eax = Of(RegisterSpace.Gpr, 0x00, "EAX");
        var xmmLow = Of(RegisterSpace.Gpr, 0x40, "XMM0_LO", 64);
        var xmmHigh = Of(RegisterSpace.Gpr, 0x41, "XMM0_HI", 64);
        var cs = Of(RegisterSpace.Srb, 0x0E1, "CS Sel", 16);
        var sysCfgSrb = Of(RegisterSpace.Srb, 0x111, "SYS_CFG");
        var sysCfgMsr = Of(RegisterSpace.Msr, 0xC001_0010, "SYS_CFG", 64);
        var apic = Of(RegisterSpace.ApicLocal, 0x20, "Local APIC ID [20]");

        return new RegisterSetContent(
            [eax, xmmLow, xmmHigh, cs, sysCfgSrb, sysCfgMsr, apic],
            [],
            [new CombinationEntry("XMM0", 128, RegisterAccess.ReadWrite, null, null, [xmmHigh, xmmLow])],
            [new CompoundEntry("CS Sel", 16, RegisterAccess.ReadWrite, null, null, cs, [cs], null)],
            []);
    }
}
