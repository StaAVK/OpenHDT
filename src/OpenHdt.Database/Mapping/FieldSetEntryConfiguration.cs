using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class FieldSetEntryConfiguration : IEntityTypeConfiguration<FieldSetEntry>
{
    public const string FieldSetId = "FieldSetId";

    public void Configure(EntityTypeBuilder<FieldSetEntry> builder)
    {
        builder.ToTable("field_set");
        builder.Property<long>(RegisterDatabaseContext.Id).HasColumnName("id");
        builder.HasKey(RegisterDatabaseContext.Id);
        builder.Property<long>(RegisterSetContentConfiguration.SetId).HasColumnName("set_id");

        builder.HasMany(f => f.Fields).WithOne().HasForeignKey(FieldSetId);
    }
}
