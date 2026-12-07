using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

/// <summary>
/// The model classes mapped onto the tables of the schema. Keys and foreign keys are shadow properties: the model
/// keeps identity by instance and never sees them. The schema itself comes from its DDL, not from this mapping.
/// </summary>
internal sealed class RegisterDatabaseContext(DbContextOptions<RegisterDatabaseContext> options) : DbContext(options)
{
    public const string Id = "Id";

    public DbSet<CpuEntry> Cpus => Set<CpuEntry>();

    public DbSet<RegisterSetContent> Sets => Set<RegisterSetContent>();

    /// <summary>A context over a connection the caller has opened and disposes.</summary>
    public static RegisterDatabaseContext Over(SqliteConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        return new RegisterDatabaseContext(new DbContextOptionsBuilder<RegisterDatabaseContext>().UseSqlite(connection).Options);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.ApplyConfiguration(new SourceInfoConfiguration());
        modelBuilder.ApplyConfiguration(new RegisterSetContentConfiguration());
        modelBuilder.ApplyConfiguration(new CpuEntryConfiguration());
        modelBuilder.ApplyConfiguration(new FieldSetEntryConfiguration());
        modelBuilder.ApplyConfiguration(new FieldEntryConfiguration());
        modelBuilder.ApplyConfiguration(new FieldValueEntryConfiguration());
        modelBuilder.ApplyConfiguration(new RegisterEntryConfiguration());
        modelBuilder.ApplyConfiguration(new CombinationEntryConfiguration());
        modelBuilder.ApplyConfiguration(new CombinationPartConfiguration());
        modelBuilder.ApplyConfiguration(new CompoundEntryConfiguration());
        modelBuilder.ApplyConfiguration(new CompoundWriteConfiguration());
        modelBuilder.ApplyConfiguration(new CacheArrayEntryConfiguration());
    }
}
