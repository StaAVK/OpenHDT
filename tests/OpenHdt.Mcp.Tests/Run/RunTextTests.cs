using OpenHdt.Mcp.Run;
using OpenHdt.Session.Mode;

namespace OpenHdt.Mcp.Tests.Run;

/// <summary>How the mode reads in cpu_info.</summary>
public sealed class RunTextTests
{
    [Theory]
    [InlineData(CpuOperatingMode.Real, CodeWidth.Bits16, false, false, "real, 16-bit code")]
    [InlineData(CpuOperatingMode.Protected, CodeWidth.Bits32, true, false, "protected, 32-bit code, paging")]
    [InlineData(CpuOperatingMode.Long, CodeWidth.Bits32, true, true, "long, compatibility, 32-bit code, paging, PAE")]
    [InlineData(CpuOperatingMode.Long, CodeWidth.Bits64, true, true, "long, 64-bit code, paging, PAE")]
    public void Mode_Words(CpuOperatingMode mode, CodeWidth code, bool paging, bool pae, string expected) =>
        Assert.Equal(expected, RunText.Mode(new CpuMode(mode, code, paging, false, pae, false)));
}
