using OpenHdt.Hdt.Testing.Cpu;
using OpenHdt.Session.Run;

namespace OpenHdt.Session.Tests.Run;

/// <summary>Steps by count.</summary>
public sealed class StepTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Steps_CountTimes()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.CsSelector] = 0xF000;
        rig.Core.Gpr[FakeHdtCore.Rip] = 0x100;
        rig.Model.Stepped = m => m.Cores[0].Gpr[FakeHdtCore.Rip] += 2;

        await rig.Session.Run.StepAsync(3, ct: Ct);

        Assert.Equal(new CodeAddress(0xF000, 0x106), await CodeAddress.ReadAsync(rig.Session.Registers, ct: Ct));
        Assert.Empty(rig.Model.Violations);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10001)]
    public async Task CountOutside1To10000_IsRefused_BeforeAnyStep(int count)
    {
        var rig = await SessionRig.OpenAsync();
        int commands = rig.Model.Commands.Count;

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () => await rig.Session.Run.StepAsync(count, ct: Ct));

        Assert.Equal(commands, rig.Model.Commands.Count);
    }
}
