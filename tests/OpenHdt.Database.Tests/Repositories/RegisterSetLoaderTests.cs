using OpenHdt.Database.Model;
using OpenHdt.Database.Repositories;

namespace OpenHdt.Database.Tests.Repositories;

public sealed class RegisterSetLoaderTests
{
    [Fact]
    public void ASetComesBackAsItWasWritten()
    {
        using var directory = new TempDirectory();
        var written = SampleContent.Set();
        string path = directory.File("set.db");
        RegisterRepository.Create(path, SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "Barton", 38, 5, 7, written)));

        var database = RegisterRepository.Open(path);
        var set = database.LoadSet(0x106A_0003);

        Assert.NotNull(set);
        Assert.Equal(written.Registers.Select(Describe), set.Registers.Select(Describe));
        Assert.Equal(["WIDE", "ADDR"], set.Combinations.Select(c => c.Name));
        Assert.Equal(["HIGH", "LOW"], set.Combinations[0].Parts.Select(p => p.Name));

        // references point at entries of the set itself, a shared field set stays one instance
        var fieldSet = Assert.Single(set.FieldSets);
        Assert.Same(fieldSet, set.Registers[0].FieldSet);
        Assert.Same(fieldSet, set.Combinations[1].FieldSet);
        Assert.Same(set.Registers[1], set.Combinations[0].Parts[0]);
        Assert.Equal(written.FieldSets[0].Fields.Select(Describe), fieldSet.Fields.Select(Describe));

        var both = set.Compounds[0];
        Assert.Same(set.Registers[0], both.Read);
        Assert.Equal(["HIGH", "LOW"], both.Writes.Select(w => w.Name));
        Assert.Equal(7, both.Misc);
        Assert.Null(set.Compounds[1].Misc);

        Assert.Equal(["ARRAY", "COUNTED"], set.CacheArrays.Select(a => a.Name));
        var array = set.CacheArrays[0];
        Assert.Same(set.Combinations[1], array.Address);
        Assert.Same(set.Combinations[0], array.Data);
        Assert.Equal(4, array.ArrayId);
        Assert.Null(array.Indexes);
        Assert.Equal(40, set.CacheArrays[1].Indexes);
    }

    [Fact]
    public void AnUnknownCpuHasNoSet()
    {
        using var directory = new TempDirectory();
        string path = directory.File("set.db");
        RegisterRepository.Create(path, SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "Barton", 38, 5, 7, SampleContent.Set())));

        var database = RegisterRepository.Open(path);

        Assert.Null(database.LoadSet(0x0069_0003));
    }

    [Fact]
    public void TheValuesOfAFieldKeepTheOrderOfTheSource()
    {
        using var directory = new TempDirectory();
        var field = new FieldEntry("Type", 0, 2, RegisterAccess.ReadWrite, null, [new(6, "WB"), new(0, "UC"), new(1, "WC")]);
        var fieldSet = new FieldSetEntry([field]);
        var register = new RegisterEntry(RegisterSpace.Srb, 0x10, "R", 32, RegisterAccess.ReadWrite, null, fieldSet);
        string path = directory.File("order.db");
        RegisterRepository.Create(path, SampleContent.Content(
            new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "A", 38, 5, 7, new RegisterSetContent([register], [fieldSet], [], [], []))));

        var database = RegisterRepository.Open(path);
        var set = database.LoadSet(0x006A_0003);

        Assert.NotNull(set);
        Assert.Equal(["6:WB", "0:UC", "1:WC"], set.FieldSets[0].Fields[0].Values.Select(v => $"{v.Value}:{v.Name}"));
    }

    [Fact]
    public void AValueTheSchemaDoesNotAllowIsInvalidData()
    {
        using var directory = new TempDirectory();
        string path = directory.File("spoiled.db");
        RegisterRepository.Create(path, SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "A", 38, 5, 7, SampleContent.Set())));
        SqliteFile.Execute(path, "UPDATE register SET space = 'Dram' WHERE name = 'HIGH'");

        // the whole file is read when it opens
        Assert.Throws<InvalidDataException>(() => RegisterRepository.Open(path));
    }

    [Fact]
    public void AWidthBeyondIntIsInvalidData()
    {
        using var directory = new TempDirectory();
        string path = directory.File("wide.db");
        RegisterRepository.Create(path, SampleContent.Content(new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "A", 38, 5, 7, SampleContent.Set())));
        SqliteFile.Execute(path, "UPDATE register SET bits = 4294967296 WHERE name = 'HIGH'");

        // the whole file is read when it opens
        Assert.Throws<InvalidDataException>(() => RegisterRepository.Open(path));
    }

    private static string Describe(RegisterEntry r) =>
        $"{r.Space}:{r.Name}@{r.Address:X}/{r.Bits}/{r.Access}/{r.Description}/{r.FieldSet is not null}";

    private static string Describe(FieldEntry f) =>
        $"{f.Name}:{f.Lo}-{f.Hi}/{f.Access}/{f.Description}/{string.Join(",", f.Values.Select(v => $"{v.Value}={v.Name}"))}";
}
