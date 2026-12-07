using ModelContextProtocol;
using OpenHdt.Mcp.Registers;

namespace OpenHdt.Mcp.Tests.Registers;

/// <summary>Registers by Kind:Name or an unambiguous bare name, and their search.</summary>
public sealed class RegisterToolsTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task KindAndNameOrABareName_ValuesAtTheWidthOfTheRegister()
    {
        await using var rig = new McpRig();
        rig.Core.Gpr[McpRig.Eax] = 0x1234_5678;
        rig.Core.Msr[McpRig.SysCfg] = 0x6_0600;

        var text = await new RegisterTools(rig.Host).ReadAsync(["rax", "Msr:sys_cfg", "srb: SYS_CFG"], ct: Ct);

        Assert.StartsWith("Gpr:rAX = 12345678\nMsr:SYS_CFG = 0000000000060600\nSrb:SYS_CFG = ", text);
    }

    [Fact]
    public async Task ABareNameOfSeveralKinds_TheErrorListsThem()
    {
        await using var rig = new McpRig();

        var error = await Assert.ThrowsAsync<McpException>(() => new RegisterTools(rig.Host).ReadAsync(["SYS_CFG"], ct: Ct));

        Assert.Equal("SYS_CFG is in several kinds, name one: Srb:SYS_CFG, Msr:SYS_CFG", error.Message);
    }

    [Theory]
    [InlineData("NOPE")]
    [InlineData("Msr:rAX")]
    public async Task AMissingName_TheErrorPointsToTheSearch(string name)
    {
        await using var rig = new McpRig();

        var error = await Assert.ThrowsAsync<McpException>(() => new RegisterTools(rig.Host).ReadAsync([name], ct: Ct));

        Assert.Equal($"no register {name}; look it up with search_registers", error.Message);
    }

    [Fact]
    public async Task Write_GoesToTheRegister()
    {
        await using var rig = new McpRig();
        var tools = new RegisterTools(rig.Host);

        Assert.Equal("Gpr:rAX = 0000BEEF", await tools.WriteAsync("rAX", "beef", ct: Ct));
        Assert.Equal("Gpr:rAX = 0000BEEF", await tools.WriteAsync("rAX", "0000_0000_0000_beef", ct: Ct));
        Assert.Equal("Srb:CS Sel = F000", await tools.WriteAsync("CS Sel", "F000", ct: Ct));

        Assert.Equal(0xBEEFUL, rig.Core.Gpr[McpRig.Eax]);
        Assert.Equal(0xF000UL, rig.Core.Srb[0x0E1]);
        Assert.False(rig.Core.Srb.ContainsKey(0x204));
    }

    [Fact]
    public async Task Write_AllCopies_EveryCopyOfTheSrb()
    {
        await using var rig = new McpRig();

        Assert.Equal("Srb:CS Sel = F000", await new RegisterTools(rig.Host).WriteAsync("CS Sel", "F000", all_copies: true, ct: Ct));

        Assert.Equal(0xF000UL, rig.Core.Srb[0x204]);
        Assert.Equal(0xF000UL, rig.Core.Srb[0x0E1]);
    }

    [Fact]
    public async Task Write_AValueWiderThanTheRegisterIsRefused()
    {
        await using var rig = new McpRig();

        await Assert.ThrowsAsync<McpException>(() => new RegisterTools(rig.Host).WriteAsync("rAX", "1_0000_0000", ct: Ct));
    }

    [Fact]
    public async Task Search_RegistersWithTheirMatchingFields_CutAtTheLimit()
    {
        await using var rig = new McpRig();
        var tools = new RegisterTools(rig.Host);

        Assert.Equal(
            "Msr:SYS_CFG  64 bit  - system configuration\n    MtrrVarDramEn[20:20]  - MTRR variable DRAM enable\n",
            await tools.SearchAsync("dram", ct: Ct));
        Assert.Equal("Srb:CS Base  32 bit\nSrb:CS Sel  16 bit\n... 2 more\n", await tools.SearchAsync("cs", 2, Ct));
        Assert.Equal("nothing found", await tools.SearchAsync("no such thing", ct: Ct));
        await Assert.ThrowsAsync<McpException>(() => tools.SearchAsync("cs", 201, Ct));
    }
}
