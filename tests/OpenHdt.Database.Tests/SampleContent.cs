using OpenHdt.Database.Model;

namespace OpenHdt.Database.Tests;

/// <summary>A small set with every kind of entry, made up for tests: no data of AMD.</summary>
internal static class SampleContent
{
    public static SourceInfo Source { get; } =
        new("test", "sample.mdb", "00", "tests", new DateTimeOffset(2026, 11, 17, 0, 0, 0, TimeSpan.Zero));

    public static RegisterSetContent Set()
    {
        var memoryType = new FieldEntry("Type", 0, 2, RegisterAccess.ReadWrite, "memory type", [new(0, "UC"), new(6, "WB")]);
        var shared = new FieldSetEntry([memoryType, new FieldEntry("Enable", 11, 11, RegisterAccess.ReadOnly, null, [])]);

        var low = new RegisterEntry(RegisterSpace.Srb, 0x10, "LOW", 32, RegisterAccess.ReadWrite, null, shared);
        var high = new RegisterEntry(RegisterSpace.Srb, 0x11, "HIGH", 32, RegisterAccess.ReadWrite, "upper half", shared);
        var alias = new RegisterEntry(RegisterSpace.Srb, 0x11, "HIGH_ALIAS", 16, RegisterAccess.ReadOnly, null, null);
        var msr = new RegisterEntry(RegisterSpace.Msr, 0xC001_0010, "LOW", 64, RegisterAccess.ReadWrite, null, null);

        var wide = new CombinationEntry("WIDE", 64, RegisterAccess.ReadWrite, null, null, [high, low]);
        var address = new CombinationEntry("ADDR", 32, RegisterAccess.ReadWrite, null, shared, [low]);
        var compound = new CompoundEntry("BOTH", 32, RegisterAccess.ReadWrite, null, null, low, [high, low], 7);
        var plain = new CompoundEntry("PLAIN", 32, RegisterAccess.ReadWrite, null, null, high, [high], null);
        var array = new CacheArrayEntry("ARRAY", 4, address, wide);
        var counted = new CacheArrayEntry("COUNTED", 7, address, wide, 40);

        return new RegisterSetContent([low, high, alias, msr], [shared], [wide, address], [compound, plain], [array, counted]);
    }

    public static DatabaseContent Content(params CpuEntry[] cpus) => new(Source, cpus);
}
