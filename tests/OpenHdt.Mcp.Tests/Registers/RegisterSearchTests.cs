using OpenHdt.Database.Model;
using OpenHdt.Mcp.Registers;

namespace OpenHdt.Mcp.Tests.Registers;

/// <summary>
/// The search over the set by words of names and descriptions, on a small made-up set.
/// </summary>
public sealed class RegisterSearchTests
{
    private static readonly RegisterSetContent Registers = Set();

    [Fact]
    public void RanksGoExactNameThenPrefixThenName()
    {
        var found = RegisterNames.Search(Registers, "eax");

        Assert.Equal(["Gpr:EAX", "Gpr:EAX_SHADOW", "Srb:SHADOW EAX"], found.Select(m => m.Register.ToString()));
        Assert.Equal([RegisterMatchRank.ExactName, RegisterMatchRank.NamePrefix, RegisterMatchRank.Name], found.Select(m => m.Rank));
    }

    [Fact]
    public void EveryWordMustBeFound_InAnyOrderAndCase()
    {
        var match = Assert.Single(RegisterNames.Search(Registers, "CTL mc"));

        Assert.Equal("MC2_CTL", match.Register.Name);
        Assert.Equal(RegisterMatchRank.Name, match.Rank);
        Assert.Empty(RegisterNames.Search(Registers, "mc status"));
    }

    [Fact]
    public void WordsMaySplitBetweenTheNameAndTheDescription()
    {
        var match = Assert.Single(RegisterNames.Search(Registers, "mc2   machine\tcontrol"));

        Assert.Equal("MC2_CTL", match.Register.Name);
        Assert.Equal(RegisterMatchRank.Description, match.Rank);
    }

    [Fact]
    public void AFieldFindsItsRegister_AndIsReported()
    {
        var match = Assert.Single(RegisterNames.Search(Registers, "memory type"));

        Assert.Equal("Msr:MTRR_DEF", match.Register.ToString());
        Assert.Equal(RegisterMatchRank.Field, match.Rank);
        Assert.Equal("MT", Assert.Single(match.Fields).Name);
    }

    [Fact]
    public void FieldsAreReportedAtAHigherRankToo()
    {
        var match = Assert.Single(RegisterNames.Search(Registers, "mtrr"));

        Assert.Equal(RegisterMatchRank.NamePrefix, match.Rank);
        Assert.Equal("E", Assert.Single(match.Fields).Name);
        Assert.Empty(Assert.Single(RegisterNames.Search(Registers, "mc2_ctl")).Fields);
    }

    [Fact]
    public void WordsSplitBetweenARegisterAndItsFieldAreNoMatch()
    {
        Assert.Empty(RegisterNames.Search(Registers, "cr0 paging"));
        Assert.Equal(["Srb:SR CR0"], RegisterNames.Search(Registers, "paging").Select(m => m.Register.ToString()));
    }

    [Fact]
    public void RegistersOfOneNameInTwoKindsAreTwoMatches_InTheOrderOfKinds()
    {
        var found = RegisterNames.Search(Registers, "sys_cfg");

        Assert.Equal(["Srb:SYS_CFG", "Msr:SYS_CFG"], found.Select(m => m.Register.ToString()));
        Assert.All(found, m => Assert.Equal(RegisterMatchRank.ExactName, m.Rank));
    }

    [Fact]
    public void PhysicalRegistersAreSearched_ApicIsNot()
    {
        Assert.Equal(["Gpr:XMM0_LO", "Gpr:XMM0_HI"], RegisterNames.Search(Registers, "xmm0").Select(m => m.Register.ToString()));
        Assert.Empty(RegisterNames.Search(Registers, "apic"));
    }

    [Theory]
    [InlineData("")]
    [InlineData(" \t ")]
    public void AQueryWithoutWordsIsRefused(string text)
    {
        Assert.Throws<ArgumentException>(() => RegisterNames.Search(Registers, text));
    }

    private static RegisterSetContent Set()
    {
        RegisterEntry Of(RegisterSpace space, ulong address, string name, string? description = null, FieldSetEntry? fields = null) =>
            new(space, address, name, 32, RegisterAccess.ReadWrite, description, fields);

        var mtrrFields = new FieldSetEntry(
        [
            new FieldEntry("MT", 0, 7, RegisterAccess.ReadWrite, "Memory Type", []),
            new FieldEntry("E", 11, 11, RegisterAccess.ReadWrite, "MTRR Enable", []),
        ]);
        var cr0Fields = new FieldSetEntry(
        [
            new FieldEntry("PE", 0, 0, RegisterAccess.ReadWrite, "Protection Enable", []),
            new FieldEntry("PG", 31, 31, RegisterAccess.ReadWrite, "Paging", []),
        ]);

        var eax = Of(RegisterSpace.Gpr, 0x00, "EAX");
        var shadow = Of(RegisterSpace.Gpr, 0x01, "EAX_SHADOW");
        var xmmLow = Of(RegisterSpace.Gpr, 0x40, "XMM0_LO");
        var xmmHigh = Of(RegisterSpace.Gpr, 0x41, "XMM0_HI");
        var cr0 = Of(RegisterSpace.Srb, 0x000, "SR CR0", fields: cr0Fields);
        var shadowSrb = Of(RegisterSpace.Srb, 0x050, "SHADOW EAX");
        var sysCfgSrb = Of(RegisterSpace.Srb, 0x111, "SYS_CFG");
        var sysCfgMsr = Of(RegisterSpace.Msr, 0xC001_0010, "SYS_CFG", "system configuration");
        var mc2 = Of(RegisterSpace.Msr, 0x408, "MC2_CTL", "bus unit  machine check control");
        var mtrr = Of(RegisterSpace.Msr, 0x2FF, "MTRR_DEF", "default type", mtrrFields);
        var apic = Of(RegisterSpace.ApicLocal, 0x20, "Local APIC ID [20]", "apic id");

        return new RegisterSetContent(
            [eax, shadow, xmmLow, xmmHigh, cr0, shadowSrb, sysCfgSrb, sysCfgMsr, mc2, mtrr, apic],
            [mtrrFields, cr0Fields],
            [],
            [],
            []);
    }
}
