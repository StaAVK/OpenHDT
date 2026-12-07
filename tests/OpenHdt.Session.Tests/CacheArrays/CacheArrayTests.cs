using OpenHdt.Bits;
using OpenHdt.Database.Model;
using OpenHdt.Session.CacheArrays;

namespace OpenHdt.Session.Tests.CacheArrays;

/// <summary>
/// Cache arrays by the description of the set: the select by the names of its fields, the data parts in the
/// order of the set, the first one high; written before the select with W. Made-up set shaped like K7, no data of AMD.
/// </summary>
public sealed class CacheArrayTests
{
    private const uint DSelect = 0xC001_21A0;
    private const uint DLow = 0xC001_21A2;
    private const uint DHigh = 0xC001_21A3;
    private const uint L2Select = 0xC001_2168;
    private const uint L2High = 0xC001_2169;
    private const uint L2Low = 0xC001_216A;
    private const uint L2Middle = 0xC001_216B;
    private const uint ISelect = 0xC001_21D4;
    private const uint ILow = 0xC001_21BF;
    private const uint IHigh = 0xC001_21D1;

    private const string TagA = "DCache Tag A Array";
    private const string TagB = "DCache Tag B Array";
    private const string L2Data = "L2 Data Array";
    private const string BranchTarget = "ICache Branch Target Array";

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    [Fact]
    public async Task List_SizesFromTheWidthsOfTheFields()
    {
        var (rig, _) = await OpenAsync();

        var arrays = rig.Session.CacheArrays.List();

        Assert.Equal([TagA, TagB, L2Data, BranchTarget], arrays.Select(a => a.Name));
        Assert.Equal((1, 2, 512, 1, 64, true), Shape(arrays[1]));
        Assert.Equal((4, 16, 512, 8, 96, true), Shape(arrays[2]));
        Assert.Equal((3, 1, 1024, 1, 64, false), Shape(arrays[3]));
        Assert.Contains(arrays[0].DataFields, f => f.Name == "Tag");
    }

    [Fact]
    public async Task Find_IgnoresCase_UnknownRefused()
    {
        var (rig, _) = await OpenAsync();

        Assert.Equal(L2Data, rig.Session.CacheArrays.Find("l2 data array").Name);
        Assert.Throws<KeyNotFoundException>(() => rig.Session.CacheArrays.Find("L2 Data"));
    }

    [Fact]
    public async Task Read_SelectThenDataHighFirst()
    {
        var (rig, model) = await OpenAsync();
        ulong element = 1UL << 24 | 1UL << 28 | 0x1A5UL << 6;
        model.Elements[(DSelect, element)] = [0xF, 0xDC00_0004];

        var value = await rig.Session.CacheArrays.ReadAsync(TagB, new CacheElement(1, 0x1A5, 0), ct: Ct);

        Assert.Equal(0xF_DC00_0004UL, value.ToUInt64());
        Assert.Equal(64, value.Length);
        Assert.Equal([$"wr {DSelect:X} {element:X}", $"rd {DHigh:X}", $"rd {DLow:X}"], model.Log);
        Assert.Empty(rig.Model.Violations);
    }

    [Fact]
    public async Task Write_DataInOrderThenTheSelectWithW_ReadsBack()
    {
        var (rig, model) = await OpenAsync();
        var element = new CacheElement(3, 0x1FF, 5);
        var value = BitString.FromUInt128((UInt128)0x8D << 64 | 0x1234_5678_9ABC_DEF0, 96);
        ulong select = 4UL << 24 | 3UL << 20 | 0x1FFUL << 6 | 5UL << 3;

        await rig.Session.CacheArrays.WriteAsync(L2Data, element, value, ct: Ct);

        Assert.Equal([$"wr {L2High:X} 8D", $"wr {L2Middle:X} 12345678", $"wr {L2Low:X} 9ABCDEF0", $"wr {L2Select:X} {select | 1UL << 31:X}"], model.Log);
        Assert.Equal(value, await rig.Session.CacheArrays.ReadAsync(L2Data, element, ct: Ct));
        Assert.Empty(rig.Model.Violations);
    }

    [Theory]
    [InlineData(TagA, 22)]
    [InlineData(L2Data, 30)]
    public async Task KeepCheckBits_SetsSpOrSe(string array, int bit)
    {
        var (rig, model) = await OpenAsync();
        int bits = rig.Session.CacheArrays.Find(array).DataBits;

        await rig.Session.CacheArrays.WriteAsync(array, default, BitString.AllZeros(bits), keepCheckBits: true, ct: Ct);

        ulong select = Convert.ToUInt64(model.Log[^1].Split(' ')[2], 16);
        Assert.Equal(1UL, select >> bit & 1);
        Assert.Equal(1UL, select >> 31 & 1);
    }

    [Fact]
    public async Task Write_WithoutKeepCheckBits_LeavesSpZero()
    {
        var (rig, model) = await OpenAsync();

        await rig.Session.CacheArrays.WriteAsync(TagA, default, BitString.AllZeros(64), ct: Ct);

        Assert.Equal($"wr {DSelect:X} 80000000", model.Log[^1]);
    }

    [Theory]
    [InlineData(TagA, 2, 0, 0)]
    [InlineData(TagA, 0, 512, 0)]
    [InlineData(TagA, 0, 0, 1)]
    [InlineData(L2Data, 16, 0, 0)]
    [InlineData(L2Data, 0, 0, 8)]
    [InlineData(BranchTarget, 1, 0, 0)]
    [InlineData(TagA, -1, 0, 0)]
    public async Task ElementOutOfTheArray_Refused(string array, int way, int index, int bank)
    {
        var (rig, model) = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(
            async () => await rig.Session.CacheArrays.ReadAsync(array, new CacheElement(way, index, bank), ct: Ct));
        Assert.Empty(model.Log);
    }

    [Fact]
    public async Task WrongWidth_Refused()
    {
        var (rig, model) = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentException>(
            async () => await rig.Session.CacheArrays.WriteAsync(L2Data, default, BitString.AllZeros(64), ct: Ct));
        Assert.Empty(model.Log);
    }

    [Fact]
    public async Task KeepCheckBits_WithoutSp_Refused()
    {
        var (rig, model) = await OpenAsync();

        await Assert.ThrowsAsync<ArgumentException>(
            async () => await rig.Session.CacheArrays.WriteAsync(BranchTarget, default, BitString.AllZeros(64), keepCheckBits: true, ct: Ct));
        Assert.Empty(model.Log);
    }

    [Fact]
    public async Task BranchTarget_WriteBitWhereTheSetSaysIt()
    {
        var (rig, model) = await OpenAsync();

        await rig.Session.CacheArrays.WriteAsync(BranchTarget, new CacheElement(0, 0x3FF, 0), BitString.AllZeros(64), ct: Ct);

        ulong select = 3UL << 24 | 0x3FFUL << 4 | 1UL << 21;
        Assert.Equal($"wr {ISelect:X} {select:X}", model.Log[^1]);
    }

    private static (int ArrayId, int Ways, int Indexes, int Banks, int DataBits, bool CanKeep) Shape(CacheArray a) =>
        (a.ArrayId, a.Ways, a.Indexes, a.Banks, a.DataBits, a.CanKeepCheckBits);

    private static async Task<(SessionRig Rig, CacheArrayModel Model)> OpenAsync()
    {
        var rig = await SessionRig.OpenAsync(Set());
        var model = new CacheArrayModel(rig.Model);
        model.Add(DSelect, [DHigh, DLow], 22);
        model.Add(L2Select, [L2High, L2Middle, L2Low], 30);
        model.Add(ISelect, [IHigh, ILow]);

        return (rig, model);
    }

    private static RegisterSetContent Set()
    {
        var basic = SessionRig.Set();
        var registers = basic.Registers.ToList();
        var fieldSets = basic.FieldSets.ToList();

        RegisterEntry Msr(uint number)
        {
            var entry = new RegisterEntry(RegisterSpace.Msr, number, $"SRB {number & 0xFFF:X}", 32, RegisterAccess.ReadWrite, null, null);
            registers.Add(entry);

            return entry;
        }

        CombinationEntry Combination(string name, int bits, (string Name, int Lo, int Hi)[] fields, params RegisterEntry[] parts)
        {
            var set = new FieldSetEntry([.. fields.Select(f => new FieldEntry(f.Name, f.Lo, f.Hi, RegisterAccess.ReadWrite, null, []))]);
            fieldSets.Add(set);

            return new CombinationEntry(name, bits, RegisterAccess.ReadWrite, null, set, parts);
        }

        var dSelect = Msr(DSelect);
        var dLow = Msr(DLow);
        var dHigh = Msr(DHigh);
        var l2Select = Msr(L2Select);
        var l2High = Msr(L2High);
        var l2Middle = Msr(L2Middle);
        var l2Low = Msr(L2Low);
        var iSelect = Msr(ISelect);
        var iLow = Msr(ILow);
        var iHigh = Msr(IHigh);

        var tagAddress = Combination("DCacheTagArrayAddr", 32,
            [("Index", 6, 14), ("SP", 22, 22), ("ArrayID", 24, 27), ("WAY", 28, 28), ("W", 31, 31)], dSelect);
        var tagData = Combination("DCacheTagArrayData", 64, [("V", 2, 2), ("Tag", 12, 35)], dHigh, dLow);
        var l2Address = Combination("L2DataAddr", 32,
            [("Bank", 3, 5), ("Index", 6, 14), ("WAY", 20, 23), ("ArrayID", 24, 27), ("SE", 30, 30), ("W", 31, 31)], l2Select);
        var l2Data = Combination("L2DataData", 96, [("Data", 0, 63), ("ECC", 64, 71)], l2High, l2Middle, l2Low);
        var branchAddress = Combination("ICacheBranchTargetAddr", 32, [("Index", 4, 13), ("W", 21, 21), ("ArrayID", 24, 27)], iSelect);
        var branchData = Combination("ICacheBranchTargetData", 64, [("Target Address", 0, 31), ("C", 32, 32)], iHigh, iLow);

        CacheArrayEntry[] arrays =
        [
            new(TagA, 0, tagAddress, tagData),
            new(TagB, 1, tagAddress, tagData),
            new(L2Data, 4, l2Address, l2Data),
            new(BranchTarget, 3, branchAddress, branchData),
        ];

        return new RegisterSetContent(registers, fieldSets,
            [.. basic.Combinations, tagAddress, tagData, l2Address, l2Data, branchAddress, branchData], basic.Compounds, arrays);
    }
}
