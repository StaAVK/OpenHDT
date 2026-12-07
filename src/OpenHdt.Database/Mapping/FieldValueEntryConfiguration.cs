using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class FieldValueEntryConfiguration : IEntityTypeConfiguration<FieldValueEntry>
{
    public const string FieldId = "FieldId";

    public void Configure(EntityTypeBuilder<FieldValueEntry> builder)
    {
        builder.ToTable("field_value");
        builder.Property<long>(RegisterDatabaseContext.Id).HasColumnName("id");
        builder.HasKey(RegisterDatabaseContext.Id);
        builder.Property<long>(FieldId).HasColumnName("field_id");

        builder.Property(v => v.Value).HasColumnName("value").HasConversion<UInt64Converter>();
        builder.Property(v => v.Name).HasColumnName("name");
    }
}
