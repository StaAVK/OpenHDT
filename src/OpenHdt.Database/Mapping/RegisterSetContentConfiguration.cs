using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class RegisterSetContentConfiguration : IEntityTypeConfiguration<RegisterSetContent>
{
    public const string SetId = "SetId";

    public void Configure(EntityTypeBuilder<RegisterSetContent> builder)
    {
        builder.ToTable("register_set");
        builder.Property<long>(RegisterDatabaseContext.Id).HasColumnName("id");
        builder.HasKey(RegisterDatabaseContext.Id);

        builder.HasMany(s => s.Registers).WithOne().HasForeignKey(SetId);
        builder.HasMany(s => s.FieldSets).WithOne().HasForeignKey(SetId);
        builder.HasMany(s => s.Combinations).WithOne().HasForeignKey(SetId);
        builder.HasMany(s => s.Compounds).WithOne().HasForeignKey(SetId);
        builder.HasMany(s => s.CacheArrays).WithOne().HasForeignKey(SetId);
    }
}
