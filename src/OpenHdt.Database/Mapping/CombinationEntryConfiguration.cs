using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class CombinationEntryConfiguration : IEntityTypeConfiguration<CombinationEntry>
{
    public const string CombinationId = "CombinationId";

    public void Configure(EntityTypeBuilder<CombinationEntry> builder)
    {
        builder.ToTable("combination");
        builder.Property<long>(RegisterDatabaseContext.Id).HasColumnName("id");
        builder.HasKey(RegisterDatabaseContext.Id);
        builder.Property<long>(RegisterSetContentConfiguration.SetId).HasColumnName("set_id");

        builder.Property(c => c.Name).HasColumnName("name");
        builder.Property(c => c.Bits).HasColumnName("bits");
        builder.Property(c => c.Access).HasColumnName("access").HasConversion<NameConverter<RegisterAccess>>();
        builder.Property(c => c.Description).HasColumnName("description");

        builder.Property<long?>(FieldSetEntryConfiguration.FieldSetId).HasColumnName("field_set_id");
        builder.HasOne(c => c.FieldSet).WithMany().HasForeignKey(FieldSetEntryConfiguration.FieldSetId);

        // the parts in order come from the links; the field behind Parts is a cache, not a navigation
        builder.Ignore(c => c.Parts);
        builder.HasMany(c => c.PartLinks).WithOne().HasForeignKey(CombinationId);
    }
}
