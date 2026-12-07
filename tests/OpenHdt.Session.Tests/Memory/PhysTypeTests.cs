using OpenHdt.Hdt.Errors;
using OpenHdt.Hdt.Operations;
using OpenHdt.Session.Memory;

namespace OpenHdt.Session.Tests.Memory;

/// <summary>
/// PHYS_TYPE in the session: the value of the fields, SRB 0x1C set for the exchange and put back, the access by
/// destination.
/// </summary>
public sealed class PhysTypeTests
{
    private const int WriteSrb = 0x5;
    private const int LoadAddress = 0x1;

    private static readonly HdtPhysType IoUc = new(HdtMemoryDestination.Io, HdtCacheMode.Uc);

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData(HdtMemoryDestination.Dram, HdtCacheMode.Wb, 0x340UL)]
    [InlineData(HdtMemoryDestination.Dram, HdtCacheMode.Uc, 0x040UL)]
    [InlineData(HdtMemoryDestination.Io, HdtCacheMode.Uc, 0x000UL)]
    [InlineData(HdtMemoryDestination.Io, HdtCacheMode.Wb, 0x300UL)]
    [InlineData(HdtMemoryDestination.Dram, HdtCacheMode.Wt, 0x240UL)]
    [InlineData(HdtMemoryDestination.Dram, HdtCacheMode.Cd, 0x1C0UL)]
    [InlineData(HdtMemoryDestination.Dram, HdtCacheMode.UcMinus, 0x3C0UL)]
    public void Value_BitSixIsTheDestination_BitsNineToSevenTheCacheMode(HdtMemoryDestination destination, HdtCacheMode cache, ulong value)
    {
        Assert.Equal(value, new HdtPhysType(destination, cache).Value);
    }

    [Fact]
    public void Default_IsDramWriteBack()
    {
        Assert.Equal(new HdtPhysType(HdtMemoryDestination.Dram, HdtCacheMode.Wb), HdtPhysType.Default);
        Assert.Equal(0x340UL, HdtPhysType.Default.Value);
    }

    [Fact]
    public async Task Read_SetsPhysTypeForTheReadAndPutsItBack()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.PhysType] = 0x180;
        byte[] data = [1, 2, 3, 4, 5, 6, 7, 8];
        rig.Model.WriteMemory(0x1000, data);

        Assert.Equal(data, await rig.Session.Memory.ReadPhysicalAsync(HdtPhysType.Default, 0x1000, data.Length, ct: Ct));

        Assert.Equal([0x340UL, 0x180UL], PhysTypeWrites(rig));
        Assert.Equal(0x180UL, rig.Core.Srb[SessionRig.PhysType]);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task ThePhysTypeAlreadySet_IsNotWrittenAtAll()
    {
        var rig = await SessionRig.OpenAsync();
        rig.Core.Srb[SessionRig.PhysType] = 0x340;

        await rig.Session.Memory.ReadPhysicalAsync(HdtPhysType.Default, 0x1000, 4, ct: Ct);

        Assert.Empty(PhysTypeWrites(rig));
    }

    [Fact]
    public async Task Io_ReadsTheSlowSideOneDwordPerTransfer()
    {
        // the BIOS ROM is not ready at the next scan [H]: a block would fail with NotReady
        var rig = await SessionRig.OpenAsync(readBusyAnswers: 2);
        byte[] rom = [0xEA, 0x5B, 0xE0, 0x00, 0xF0, 0x30, 0x34, 0x2F];
        rig.Model.WriteMemory(0xFFFF_FFF0, rom);
        rig.Core.Srb[SessionRig.PhysType] = 0x340;

        Assert.Equal(rom, await rig.Session.Memory.ReadPhysicalAsync(IoUc, 0xFFFF_FFF0, rom.Length, ct: Ct));

        Assert.Equal([0x000UL, 0x340UL], PhysTypeWrites(rig));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task AFailedRead_StillPutsPhysTypeBack()
    {
        var access = new Dictionary<HdtMemoryDestination, HdtMemoryAccess>
        {
            [HdtMemoryDestination.Dram] = HdtMemoryAccess.Block,
            [HdtMemoryDestination.Io] = HdtMemoryAccess.Block,
        };
        var rig = await SessionRig.OpenAsync(readBusyAnswers: 2, memoryAccess: access);
        rig.Core.Srb[SessionRig.PhysType] = 0x340;

        var error = await Assert.ThrowsAsync<HdtException>(async () => await rig.Session.Memory.ReadPhysicalAsync(IoUc, 0xFFFF_FFF0, 8, ct: Ct));

        Assert.Equal(HdtError.NotReady, error.Error);
        Assert.Equal(0x340UL, rig.Core.Srb[SessionRig.PhysType]);
    }

    [Fact]
    public async Task Write_GoesWithThePhysTypeGiven()
    {
        var rig = await SessionRig.OpenAsync();
        byte[] pattern = [0xDE, 0xAD, 0xBE, 0xEF, 0x55];

        await rig.Session.Memory.WritePhysicalAsync(HdtPhysType.Default, 0x0007_FF00, pattern, ct: Ct);

        Assert.Equal(pattern, Enumerable.Range(0, pattern.Length).Select(i => rig.Model.Memory[0x0007_FF00UL + (ulong)i]));
        Assert.Equal([0x340UL, 0x00UL], PhysTypeWrites(rig));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task ADestinationWithoutAccess_IsRefusedBeforeTheSrbIsTouched()
    {
        var rig = await SessionRig.OpenAsync(memoryAccess: new Dictionary<HdtMemoryDestination, HdtMemoryAccess>());

        await Assert.ThrowsAsync<ArgumentException>(async () => await rig.Session.Memory.ReadPhysicalAsync(HdtPhysType.Default, 0x1000, 4, ct: Ct));
        await Assert.ThrowsAsync<ArgumentException>(async () =>
            await rig.Session.Memory.WritePhysicalAsync(HdtPhysType.Default, 0x1000, new byte[4], ct: Ct));

        Assert.Empty(PhysTypeWrites(rig));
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
}
