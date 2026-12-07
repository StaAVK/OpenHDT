using OpenHdt.Database.Model;
using OpenHdt.Database.Repositories;

namespace OpenHdt.Database.Tests.Repositories;

public sealed class RegisterRepositoryCreateTests
{
    [Fact]
    public void CpusWithOneSetShareIt()
    {
        using var directory = new TempDirectory();
        var set = SampleContent.Set();
        string path = directory.File("one.db");

        RegisterRepository.Create(path, SampleContent.Content(
            new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "A", 38, 5, 7, set),
            new CpuEntry(0x0069_0003, 0x0FFF_FFFF, "B", 38, 5, 7, set)));

        Assert.Equal(1L, Scalar(path, "SELECT COUNT(*) FROM register_set"));
        Assert.Equal(1L, Scalar(path, "SELECT COUNT(DISTINCT set_id) FROM cpu"));
        Assert.Equal(4L, Scalar(path, "SELECT COUNT(*) FROM register"));
    }

    [Fact]
    public void TwoContentsGoToOneFileEachWithItsSource()
    {
        using var directory = new TempDirectory();
        string path = directory.File("two.db");

        RegisterRepository.Create(path,
        [
            SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "K7", 38, 5, 7, SampleContent.Set())),
            SampleContent.Content(new CpuEntry(0x002F_2003, 0x0FFF_FFFF, "K8", 78, 5, 8, SampleContent.Set())),
        ]);

        Assert.Equal(2L, Scalar(path, "SELECT COUNT(*) FROM source"));
        Assert.Equal(2L, Scalar(path, "SELECT COUNT(DISTINCT source_id) FROM cpu"));
        Assert.Equal(8L, Scalar(path, "SELECT family FROM cpu WHERE name = 'K8'"));
    }

    [Fact]
    public void OneIdcodeInTwoContentsIsRefused()
    {
        using var directory = new TempDirectory();
        string path = directory.File("twice.db");

        Assert.Throws<ArgumentException>(() => RegisterRepository.Create(path,
        [
            SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "A", 38, 5, 7, SampleContent.Set())),
            SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "B", 38, 5, 7, SampleContent.Set())),
        ]));
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void AliasesOfOneAddressAreKept()
    {
        using var directory = new TempDirectory();
        string path = WriteSample(directory);

        Assert.Equal(2L, Scalar(path, "SELECT COUNT(*) FROM register WHERE space = 'Srb' AND address = 17"));
    }

    [Fact]
    public void ASharedFieldSetIsWrittenOnce()
    {
        using var directory = new TempDirectory();
        string path = WriteSample(directory);

        Assert.Equal(1L, Scalar(path, "SELECT COUNT(*) FROM field_set"));
        Assert.Equal(2L, Scalar(path, "SELECT COUNT(*) FROM field"));
        Assert.Equal(2L, Scalar(path, "SELECT COUNT(*) FROM field_value"));
        Assert.Equal(1L, Scalar(path, "SELECT COUNT(DISTINCT field_set_id) FROM register WHERE name IN ('LOW', 'HIGH') AND space = 'Srb'"));
        Assert.Equal("WB", Scalar(path, "SELECT name FROM field_value WHERE value = 6"));
    }

    [Fact]
    public void ACompoundKeepsItsReadRegisterWritesInOrderAndMisc()
    {
        using var directory = new TempDirectory();
        string path = WriteSample(directory);

        Assert.Equal("LOW", Scalar(path, "SELECT r.name FROM compound c JOIN register r ON r.id = c.read_register_id WHERE c.name = 'BOTH'"));
        Assert.Equal("HIGH,LOW", Scalar(path, """
            SELECT group_concat(name, ',') FROM (
                SELECT r.name FROM compound_write w JOIN register r ON r.id = w.register_id
                JOIN compound c ON c.id = w.compound_id WHERE c.name = 'BOTH' ORDER BY w.position)
            """));
        Assert.Equal(7L, Scalar(path, "SELECT misc FROM compound WHERE name = 'BOTH'"));
        Assert.Null(Scalar(path, "SELECT misc FROM compound WHERE name = 'PLAIN'"));
    }

    [Fact]
    public void ACacheArrayPointsAtCombinations()
    {
        using var directory = new TempDirectory();
        string path = WriteSample(directory);

        Assert.Equal("ADDR/WIDE/4", Scalar(path, """
            SELECT a.name || '/' || d.name || '/' || x.array_id FROM cache_array x
            JOIN combination a ON a.id = x.address_combination_id JOIN combination d ON d.id = x.data_combination_id
            WHERE x.name = 'ARRAY'
            """));
        Assert.Null(Scalar(path, "SELECT indexes FROM cache_array WHERE name = 'ARRAY'"));
        Assert.Equal(40L, Scalar(path, "SELECT indexes FROM cache_array WHERE name = 'COUNTED'"));
    }

    [Fact]
    public void ACacheArrayWithoutIndexesIsRefused()
    {
        using var directory = new TempDirectory();
        var set = SampleContent.Set();
        var array = set.CacheArrays[0];
        var none = new RegisterSetContent(set.Registers, set.FieldSets, set.Combinations, set.Compounds,
            [new CacheArrayEntry(array.Name, array.ArrayId, array.Address, array.Data, 0)]);
        string path = directory.File("none.db");

        var error = Assert.Throws<ArgumentException>(() =>
            RegisterRepository.Create(path, SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "A", 38, 5, 7, none))));

        Assert.Contains("0 indexes", error.Message);
        Assert.False(File.Exists(path));
    }

    [Fact]
    public void AnAddressAboveInt64KeepsItsBits()
    {
        using var directory = new TempDirectory();
        var register = new RegisterEntry(RegisterSpace.Msr, 0xFFFF_FFFF_FFFF_FFF0, "TOP", 64, RegisterAccess.ReadWrite, null, null);
        var set = new RegisterSetContent([register], [], [], [], []);
        string path = directory.File("top.db");

        RegisterRepository.Create(path, SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "A", 38, 5, 7, set)));

        Assert.Equal(0xFFFF_FFFF_FFFF_FFF0, unchecked((ulong)(long)Scalar(path, "SELECT address FROM register")!));
    }

    [Fact]
    public void AReferenceOutsideTheSetIsRefusedAndNoFileIsLeft()
    {
        using var directory = new TempDirectory();
        var stranger = new RegisterEntry(RegisterSpace.Srb, 0x20, "STRANGER", 32, RegisterAccess.ReadWrite, null, null);
        var combination = new CombinationEntry("BAD", 32, RegisterAccess.ReadWrite, null, null, [stranger]);
        var set = new RegisterSetContent([], [], [combination], [], []);
        string path = directory.File("bad.db");

        Assert.Throws<ArgumentException>(() =>
            RegisterRepository.Create(path, SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "A", 38, 5, 7, set))));
        Assert.Empty(Directory.GetFiles(directory.Path));
    }

    [Theory]
    [InlineData(0x006A_0003u, 0x0FFF_FFFFu, 64, 5, 7)]    // not an HDT frame width
    [InlineData(0x106A_0003u, 0x0FFF_FFFFu, 38, 5, 7)]    // a bit outside the mask
    [InlineData(0x006A_0003u, 0x0FFF_FFFFu, 38, 0, 7)]    // no IR
    [InlineData(0x006A_0003u, 0x0FFF_FFFFu, 38, 33, 7)]   // IR wider than 32 bits
    [InlineData(0x006A_0003u, 0x0FFF_FFFFu, 38, 5, 0)]    // no family
    public void ACpuBreakingTheModelIsRefused(uint idcode, uint mask, int frame, int irBits, int family)
    {
        using var directory = new TempDirectory();

        Assert.Throws<ArgumentException>(() => RegisterRepository.Create(
            directory.File("bad.db"),
            SampleContent.Content(new CpuEntry(idcode, mask, "A", frame, irBits, family, SampleContent.Set()))));
    }

    [Fact]
    public void AnOldFileIsReplaced()
    {
        using var directory = new TempDirectory();
        string path = directory.File("old.db");
        File.WriteAllText(path, "not a database");

        RegisterRepository.Create(path, SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "A", 38, 5, 7, SampleContent.Set())));

        Assert.Equal(1L, Scalar(path, "SELECT COUNT(*) FROM cpu"));
        Assert.Single(Directory.GetFiles(directory.Path));
    }

    private static string WriteSample(TempDirectory directory)
    {
        string path = directory.File("sample.db");
        RegisterRepository.Create(path, SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "A", 38, 5, 7, SampleContent.Set())));

        return path;
    }

    private static object? Scalar(string path, string sql) => SqliteFile.Scalar(path, sql);
}
