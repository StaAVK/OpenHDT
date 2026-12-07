using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class FieldEntryConfiguration : IEntityTypeConfiguration<FieldEntry>
{
    public void Configure(EntityTypeBuilder<FieldEntry> builder)
    {
        builder.ToTable("field");
        builder.Property<long>(RegisterDatabaseContext.Id).HasColumnName("id");
        builder.HasKey(RegisterDatabaseContext.Id);
        builder.Property<long>(FieldSetEntryConfiguration.FieldSetId).HasColumnName("field_set_id");

        builder.Property(f => f.Name).HasColumnName("name");
        builder.Property(f => f.Lo).HasColumnName("lo");
        builder.Property(f => f.Hi).HasColumnName("hi");
        builder.Property(f => f.Access).HasColumnName("access").HasConversion<NameConverter<RegisterAccess>>();
        builder.Property(f => f.Description).HasColumnName("description");

        builder.HasMany(f => f.Values).WithOne().HasForeignKey(FieldValueEntryConfiguration.FieldId);
    }
}
