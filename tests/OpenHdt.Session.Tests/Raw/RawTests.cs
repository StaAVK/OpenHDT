namespace OpenHdt.Session.Tests.Raw;

/// <summary>HDT by numbers through the lease: registers and ports; memory is the memory service's.</summary>
public sealed class RawTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task RegistersAndPorts()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Msr[SessionRig.SysCfg] = 0x1122_3344_5566_7788;
        ulong? written = null;
        rig.Model.IoWrite = (port, bytes, value) => written = port << 32 | value;

        Assert.Equal(0x1122_3344_5566_7788UL, await rig.Session.Raw.ReadMsrAsync(SessionRig.SysCfg, ct: Ct));

        await rig.Session.Raw.WriteIoAsync(0x80, 1, 0x55, ct: Ct);
        await rig.Session.Raw.WriteSrbAsync(SessionRig.Cr4, 0x20, ct: Ct);

        Assert.Equal(0x80UL << 32 | 0x55, written);
        Assert.Equal(0x20UL, rig.Core.Srb[SessionRig.Cr4]);
        Assert.Empty(rig.Model.Violations);
    }
}
