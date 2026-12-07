using OpenHdt.Database.Model;
using OpenHdt.Database.Repositories;

namespace OpenHdt.Database.Tests.Repositories;

public sealed class RegisterRepositoryInMemoryTests
{
    [Fact]
    public void TheNarrowestMaskWinsAsInTheFile()
    {
        var any = SampleContent.Set();
        var exact = SampleContent.Set();
        var repository = new RegisterRepository(
        [
            new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "any version", 38, 5, 7, any),
            new CpuEntry(0x106A_0003, 0xFFFF_FFFF, "version 1", 74, 5, 7, exact),
        ]);

        Assert.Equal(new DatabaseCpu(0x106A_0003, 0xFFFF_FFFF, "version 1", 74, 5, 7), repository.FindCpu(0x106A_0003));
        Assert.Same(exact, repository.LoadSet(0x106A_0003));
        Assert.Equal("any version", repository.FindCpu(0x206A_0003)?.Name);
        Assert.Same(any, repository.LoadSet(0x206A_0003));
    }

    [Fact]
    public void AnUnknownIdcodeHasNoCpuAndNoSet()
    {
        var repository = new RegisterRepository([new CpuEntry(0x006A_0003, 0x0FFF_FFFF, "Barton", 38, 5, 7, SampleContent.Set())]);

        Assert.Null(repository.FindCpu(0x0069_0003));
        Assert.Null(repository.LoadSet(0x0069_0003));
    }
}
