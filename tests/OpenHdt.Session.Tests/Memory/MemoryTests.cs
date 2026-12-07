using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Memory;

namespace OpenHdt.Session.Tests.Memory;

/// <summary>Memory by linear and physical address; neither a read nor a write flushes anything.</summary>
public sealed class MemoryTests
{
    private const int Wbinvd = 9;
    private const int FlushTlb = 8;
    private const int WriteSrb = 0x5;
    private const int LoadAddress = 0x1;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task ReadLinear_AcrossTwoPages_JoinsTheirPhysicalPages()
    {
        var rig = await TwoPagesAsync();
        rig.Model.WriteMemory(0x0055_5FFE, [1, 2]);
        rig.Model.WriteMemory(0x0033_3000, [3, 4]);

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, await rig.Session.Memory.ReadLinearAsync(HdtPhysType.Default, 0x0040_3FFE, 4, ct: Ct));
    }

    [Fact]
    public async Task WriteLinear_WritesBothPages_FlushesNothing()
    {
        var rig = await TwoPagesAsync();

        await rig.Session.Memory.WriteLinearAsync(HdtPhysType.Default, 0x0040_3FFE, new byte[] { 1, 2, 3, 4 }, ct: Ct);

        Assert.Equal(0x0201UL, rig.Model.ReadMemory(0x0055_5FFE, 2));
        Assert.Equal(0x0403UL, rig.Model.ReadMemory(0x0033_3000, 2));
        Assert.Empty(rig.Miscs());
    }

    // DRAM write-back sees what the CPU holds in its cache: nothing is flushed before a read or a walk
    [Fact]
    public async Task ReadLinearAndTranslate_FlushNothing()
    {
        var rig = await TwoPagesAsync();

        await rig.Session.Memory.ReadLinearAsync(HdtPhysType.Default, 0x0040_3FFE, 4, ct: Ct);
        await rig.Session.Memory.TranslateAsync(0x0040_3000, ct: Ct);

        Assert.Empty(rig.Miscs());
    }

    [Fact]
    public async Task ThePageTables_AreReadWithDramWriteBack()
    {
        var rig = await TwoPagesAsync();

        await rig.Session.Memory.TranslateAsync(0x0040_3000, ct: Ct);

        Assert.Contains(PhysTypeWrites(rig), v => v == HdtPhysType.Default.Value);
    }

    [Fact]
    public async Task APhysTypeOfTheCaller_GoesIntoSrb1C()
    {
        var rig = await SessionRig.OpenAsync();
        var ioUc = new HdtPhysType(HdtMemoryDestination.Io, HdtCacheMode.Uc);
        rig.Core.Srb[SessionRig.PhysType] = 0x340;

        await rig.Session.Memory.ReadPhysicalAsync(ioUc, 0xFFFF_FFF0, 4, ct: Ct);

        Assert.Equal([0x000UL, 0x340UL], PhysTypeWrites(rig));
    }

    // the second page is not present: nothing is written
    [Fact]
    public async Task WriteLinear_APageNotPresent_NothingWritten()
    {
        var rig = await TwoPagesAsync(secondPresent: false);

        await Assert.ThrowsAsync<PageNotPresentException>(async () =>
            await rig.Session.Memory.WriteLinearAsync(HdtPhysType.Default, 0x0040_3FFE, new byte[] { 1, 2, 3, 4 }, ct: Ct));

        Assert.Equal(0UL, rig.Model.ReadMemory(0x0055_5FFE, 2));
        Assert.Empty(rig.Miscs());
    }

    [Fact]
    public async Task ReadLinear_Beyond32Bits_IsRefused()
    {
        var rig = await SessionRig.OpenAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(async () =>
            await rig.Session.Memory.ReadLinearAsync(HdtPhysType.Default, 0xFFFF_FFF0, 32, ct: Ct));
    }

    [Fact]
    public async Task Physical_ReadsAndWrites_FlushesNothing()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Model.WriteMemory(0x1000, [1, 2, 3, 4]);

        Assert.Equal(new byte[] { 1, 2, 3, 4 }, await rig.Session.Memory.ReadPhysicalAsync(HdtPhysType.Default, 0x1000, 4, ct: Ct));
        Assert.Empty(rig.Miscs());

        await rig.Session.Memory.WritePhysicalAsync(HdtPhysType.Default, 0x2000, new byte[] { 5, 6 }, ct: Ct);

        Assert.Equal(0x0605UL, rig.Model.ReadMemory(0x2000, 2));
        Assert.Empty(rig.Miscs());
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Flushes_TheirMiscCodes()
    {
        var rig = await SessionRig.OpenAsync();

        await rig.Session.Memory.FlushCachesAsync(ct: Ct);
        await rig.Session.Memory.FlushTlbAsync(ct: Ct);

        Assert.Equal([Wbinvd, FlushTlb], rig.Miscs().TakeLast(2));
        Assert.Empty(rig.Model.Violations);
    }

    // a write to an SRB takes its target from the LOAD_ADDRESS right before it
    private static List<ulong> PhysTypeWrites(SessionRig rig)
    {
        var writes = new List<ulong>();
        var commands = rig.Model.Commands;
        for (int i = 1; i < commands.Count; i++)
        {
            if (commands[i].Code == WriteSrb && commands[i - 1].Code == LoadAddress && commands[i - 1].Value == SessionRig.PhysType)
                writes.Add(commands[i].Value);
        }

        return writes;
    }

    // linear 0x00403000 is physical 0x00555000, linear 0x00404000 is physical 0x00333000: not one after the other
    private static async Task<SessionRig> TwoPagesAsync(bool secondPresent = true)
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.Cr0] = 1 | 1UL << 31;
        rig.Core.Srb[SessionRig.Cr3] = 0x10000;
        rig.Model.WriteMemory(0x10000 + 1 * 4, BitConverter.GetBytes(0x11000u | 1));
        rig.Model.WriteMemory(0x11000 + 3 * 4, BitConverter.GetBytes(0x0055_5000u | 1));
        rig.Model.WriteMemory(0x11000 + 4 * 4, BitConverter.GetBytes(secondPresent ? 0x0033_3000u | 1 : 0));

        return rig;
    }
}
