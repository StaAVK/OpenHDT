using OpenHdt.Database.Model;
using OpenHdt.Database.Repositories;

namespace OpenHdt.Database.Tests.Repositories;

public sealed class RegisterRepositoryTests
{
    [Fact]
    public void ACpuIsFoundByTheBitsUnderItsMask()
    {
        using var directory = new TempDirectory();
        var database = RegisterRepository.Open(Write(directory, new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "Barton", 38, 5, 7, SampleContent.Set())));

        Assert.Equal(new DatabaseCpu(0x006A_0003, 0x0FFF_FFFF, "Barton", 38, 5, 7), database.FindCpu(0x006A_0003));
        Assert.Equal("Barton", database.FindCpu(0x106A_0003)?.Name);
        Assert.Null(database.FindCpu(0x0069_0003));
    }

    [Fact]
    public void TheNarrowestMaskWins()
    {
        using var directory = new TempDirectory();
        var set = SampleContent.Set();
        var database = RegisterRepository.Open(Write(directory,
            new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "any version", 38, 5, 7, set),
            new CpuEntry(0x106A_0003, 0xFFFF_FFFF, "version 1", 74, 5, 7, set)));

        Assert.Equal("version 1", database.FindCpu(0x106A_0003)?.Name);
        Assert.Equal("any version", database.FindCpu(0x206A_0003)?.Name);
    }

    [Fact]
    public void AnotherSchemaVersionIsRefused()
    {
        using var directory = new TempDirectory();
        string path = Write(directory, new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "Barton", 38, 5, 7, SampleContent.Set()));
        // version 2 had no number of indexes of a cache array: a file of it must be converted again
        SqliteFile.Execute(path, "PRAGMA user_version = 2;");

        Assert.Throws<InvalidDataException>(() => RegisterRepository.Open(path));
    }

    [Fact]
    public void AMissingFileIsRefused()
    {
        using var directory = new TempDirectory();

        Assert.Throws<FileNotFoundException>(() => RegisterRepository.Open(directory.File("none.db")));
    }

    private static string Write(TempDirectory directory, params CpuEntry[] cpus)
    {
        string path = directory.File("registers.db");
        RegisterRepository.Create(path, SampleContent.Content(cpus));

        return path;
    }
}
