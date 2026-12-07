using OpenHdt.Bits;
using OpenHdt.Database.Model;
using OpenHdt.Session.CacheArrays;
using OpenHdt.Session.Generations;

namespace OpenHdt.Session.Tests.CacheArrays;

/// <summary>
/// Cache arrays on a K8: 64-bit data parts going low first, as HDT 9 does; the number of indexes from the set; L2 with
/// both SP and SE. Made-up set shaped like the K8 rows of HDT 9, no data of AMD.
/// </summary>
public sealed class K8CacheArrayTests
{
    private const uint DSelect = 0xC001_21A0;
    private const uint DLow = 0xC001_21A2;
    private const uint DHigh = 0xC001_21A3;
    private const uint L2Select = 0xC001_2168;
    private const uint L2Low = 0xC001_2169;
    private const uint L2High = 0xC001_216A;

    private const string Data = "DCache Data Array";
    private const string Tlb = "DCache L1 TLB A Array";
    private const string L2Data = "L2 Data Array";
    private const string L2Tag = "L2 Tag Array";
    private const uint SysInitL = 0xC001_2112;

    // SYS_INITL of DH_E6 on the board: 512 KiB of L2 (2026-11-22)
    private const ulong DhE6SysInitL = 0xC409_C0D0;

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public void TheGenerationsGiveTheirOrder()
    {
        Assert.Equal(CacheArrayPartOrder.HighFirst, ((IHdtGeneration)HdtGenerationCatalog.Find(7)!).CacheArrayPartOrder);
        Assert.Equal(CacheArrayPartOrder.LowFirst, ((IHdtGeneration)HdtGenerationCatalog.Find(8)!).CacheArrayPartOrder);
    }

    [Fact]
    public async Task Read_SelectThenDataLowFirst()
    {
        var (rig, model) = await OpenAsync();
        ulong element = 4UL << 24 | 1UL << 28 | 0x1A5UL << 6 | 3UL << 3;
        model.Elements[(DSelect, element)] = [0x1_23, 0x0123_4567_89AB_CDEF];

        var value = await rig.Session.CacheArrays.ReadAsync(Data, new CacheElement(1, 0x1A5, 3), ct: Ct);

        Assert.Equal(128, value.Length);
        Assert.Equal((UInt128)0x123 << 64 | 0x0123_4567_89AB_CDEF, value.ToUInt128());
        Assert.Equal([$"wr {DSelect:X} {element:X}", $"rd {DLow:X}", $"rd {DHigh:X}"], model.Log);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Write_DataLowFirstThenTheSelectWithW_ReadsBack()
    {
        var (rig, model) = await OpenAsync();
        var element = new CacheElement(0, 7, 2);
        var value = BitString.FromUInt128((UInt128)0x1FF << 64 | 0xFEDC_BA98_7654_3210, 128);
        ulong select = 4UL << 24 | 7UL << 6 | 2UL << 3;

        await rig.Session.CacheArrays.WriteAsync(Data, element, value, ct: Ct);

        Assert.Equal([$"wr {DLow:X} FEDCBA9876543210", $"wr {DHigh:X} 1FF", $"wr {DSelect:X} {select | 1UL << 31:X}"], model.Log);
        Assert.Equal(value, await rig.Session.CacheArrays.ReadAsync(Data, element, ct: Ct));
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Indexes_FromTheSet()
    {
        var (rig, _) = await OpenAsync();

        var tlb = rig.Session.CacheArrays.Find(Tlb);
        await rig.Session.CacheArrays.ReadAsync(Tlb, new CacheElement(0, 39, 0), ct: Ct);

        Assert.Equal((1, 40, 1), (tlb.Ways, tlb.Indexes, tlb.Banks));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await rig.Session.CacheArrays.ReadAsync(Tlb, new CacheElement(0, 40, 0), ct: Ct));
    }

    [Fact]
    public async Task KeepCheckBits_SetsSpAndSe()
    {
        var (rig, model) = await OpenAsync();

        Assert.True(rig.Session.CacheArrays.Find(L2Data).CanKeepCheckBits);
        await rig.Session.CacheArrays.WriteAsync(L2Data, default, BitString.AllZeros(128), keepCheckBits: true, ct: Ct);

        Assert.Equal($"wr {L2Select:X} {1UL << 31 | 1UL << 30 | 1UL << 29 | 4UL << 24:X}", model.Log[^1]);
    }

    [Fact]
    public async Task Write_WithoutKeepCheckBits_LeavesSpAndSeZero()
    {
        var (rig, model) = await OpenAsync();

        await rig.Session.CacheArrays.WriteAsync(L2Data, default, BitString.AllZeros(128), ct: Ct);

        Assert.Equal($"wr {L2Select:X} {1UL << 31 | 4UL << 24:X}", model.Log[^1]);
    }

    [Fact]
    public async Task L2_IndexesFromTheFieldUntilTheFirstAccess_ThenFromSysInitL()
    {
        var (rig, model) = await OpenAsync();
        var arrays = rig.Session.CacheArrays;

        Assert.Equal(1024, arrays.Find(L2Tag).Indexes);
        await arrays.ReadAsync(L2Tag, new CacheElement(3, 511, 0), ct: Ct);

        Assert.Equal($"rd {SysInitL:X}", model.Log[0]);
        Assert.Equal(512, arrays.Find(L2Tag).Indexes);
        Assert.Equal(512, arrays.Find(L2Data).Indexes);
        Assert.Equal(512, arrays.List().Single(a => a.Name == L2Tag).Indexes);
    }

    [Fact]
    public async Task L2_SizeIsReadOnce()
    {
        var (rig, model) = await OpenAsync();

        await rig.Session.CacheArrays.ReadAsync(L2Tag, default, ct: Ct);
        await rig.Session.CacheArrays.ReadAsync(L2Data, default, ct: Ct);
        await rig.Session.CacheArrays.WriteAsync(L2Data, default, BitString.AllZeros(128), ct: Ct);

        Assert.Single(model.Log, line => line == $"rd {SysInitL:X}");
    }

    [Fact]
    public async Task L2_IndexBeyondTheSize_RefusedAfterTheSizeIsRead()
    {
        var (rig, model) = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await rig.Session.CacheArrays.ReadAsync(L2Tag, new CacheElement(0, 512, 0), ct: Ct));

        Assert.Equal([$"rd {SysInitL:X}"], model.Log);
        Assert.Equal(512, rig.Session.CacheArrays.Find(L2Tag).Indexes);
    }

    [Fact]
    public async Task L1_DoesNotReadTheSizeOfL2()
    {
        var (rig, model) = await OpenAsync();

        await rig.Session.CacheArrays.ReadAsync(Data, default, ct: Ct);

        Assert.DoesNotContain($"rd {SysInitL:X}", model.Log);
        Assert.Equal(1024, rig.Session.CacheArrays.Find(L2Tag).Indexes);
    }

    [Fact]
    public async Task L2_SizeBeyondTheField_RefusedAndReadAgainNextTime()
    {
        // 1024 KiB (bits 30:28 = 100 with bit 12) in 16 ways is 1024 sets; a field Index of 6..14 holds only 512
        var (rig, model) = await OpenAsync(sysInitL: 0x4000_1000, l2IndexHi: 14);

        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await rig.Session.CacheArrays.ReadAsync(L2Tag, default, ct: Ct));
        await Assert.ThrowsAsync<InvalidOperationException>(
            async () => await rig.Session.CacheArrays.ReadAsync(L2Tag, default, ct: Ct));

        Assert.Equal(2, model.Log.Count(line => line == $"rd {SysInitL:X}"));
        Assert.Equal(512, rig.Session.CacheArrays.Find(L2Tag).Indexes);
    }

    private static async Task<(SessionRig Rig, CacheArrayModel Model)> OpenAsync(ulong sysInitL = DhE6SysInitL, int l2IndexHi = 15)
    {
        var rig = await SessionRig.OpenAsync(Set(l2IndexHi), family: 8, frame: 78);
        var model = new CacheArrayModel(rig.Model);
        model.Add(DSelect, [DHigh, DLow], 22);
        model.Add(L2Select, [L2High, L2Low], 29, 30);
        model.Watch(SysInitL);
        rig.Model.Cores[0].Msr[SysInitL] = sysInitL;

        return (rig, model);
    }

    private static RegisterSetContent Set(int l2IndexHi = 15)
    {
        var basic = SessionRig.K8Set();
        var registers = basic.Registers.ToList();
        var fieldSets = basic.FieldSets.ToList();

        RegisterEntry Msr(uint number, int bits)
        {
            var entry = new RegisterEntry(RegisterSpace.Msr, number, $"SRB {number & 0xFFF:X}", bits, RegisterAccess.ReadWrite, null, null);
            registers.Add(entry);

            return entry;
        }

        CombinationEntry Combination(string name, int bits, (string Name, int Lo, int Hi)[] fields, params RegisterEntry[] parts)
        {
            var set = new FieldSetEntry([.. fields.Select(f => new FieldEntry(f.Name, f.Lo, f.Hi, RegisterAccess.ReadWrite, null, []))]);
            fieldSets.Add(set);

            return new CombinationEntry(name, bits, RegisterAccess.ReadWrite, null, set, parts);
        }

        var dSelect = Msr(DSelect, 32);
        var dLow = Msr(DLow, 64);
        var dHigh = Msr(DHigh, 64);
        var l2Select = Msr(L2Select, 64);
        var l2Low = Msr(L2Low, 64);
        var l2High = Msr(L2High, 64);

        var dataAddress = Combination(Data + " Addr", 32,
            [("Bank", 3, 5), ("Index", 6, 14), ("SP", 22, 22), ("ArrayID", 24, 27), ("WAY", 28, 28), ("W", 31, 31)], dSelect);
        var dataData = Combination(Data + " Data", 128, [("Data", 0, 63), ("P", 64, 64), ("EDD", 65, 72)], dHigh, dLow);
        var tlbAddress = Combination(Tlb + " Addr", 32, [("Index", 0, 5), ("SP", 22, 22), ("ArrayID", 24, 27), ("W", 31, 31)], dSelect);
        var tlbData = Combination(Tlb + " Data", 128, [("LinearTag", 12, 47), ("EntryID", 122, 127)], dHigh, dLow);
        var l2Address = Combination(L2Data + " Addr", 64,
            [("Bank", 3, 5), ("Index", 6, l2IndexHi), ("WAY", 20, 23), ("ArrayID", 24, 27), ("SP", 29, 29), ("SE", 30, 30), ("W", 31, 31)], l2Select);
        var l2Data = Combination(L2Data + " Data", 128, [("ECC", 0, 7), ("Data", 64, 127)], l2High, l2Low);
        var l2TagAddress = Combination(L2Tag + " Addr", 64,
            [("Index", 6, l2IndexHi), ("WAY", 20, 23), ("ArrayID", 24, 27), ("SP", 29, 29), ("SE", 30, 30), ("W", 31, 31)], l2Select);
        var l2TagData = Combination(L2Tag + " Data", 128, [("V", 2, 2), ("Tag", 13, 39), ("LRU", 64, 95)], l2Low, l2High);

        CacheArrayEntry[] arrays =
        [
            new(Data, 4, dataAddress, dataData),
            new(Tlb, 7, tlbAddress, tlbData, 40),
            new(L2Data, 4, l2Address, l2Data),
            new(L2Tag, 0, l2TagAddress, l2TagData),
        ];

        return new RegisterSetContent(registers, fieldSets,
            [.. basic.Combinations, dataAddress, dataData, tlbAddress, tlbData, l2Address, l2Data, l2TagAddress, l2TagData], basic.Compounds, arrays);
    }
}
