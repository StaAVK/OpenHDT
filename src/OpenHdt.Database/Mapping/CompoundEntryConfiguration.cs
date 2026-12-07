using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class CompoundEntryConfiguration : IEntityTypeConfiguration<CompoundEntry>
{
    public const string CompoundId = "CompoundId";

    private const string ReadRegisterId = "ReadRegisterId";

    public void Configure(EntityTypeBuilder<CompoundEntry> builder)
    {
        builder.ToTable("compound");
        builder.Property<long>(RegisterDatabaseContext.Id).HasColumnName("id");
        builder.HasKey(RegisterDatabaseContext.Id);
        builder.Property<long>(RegisterSetContentConfiguration.SetId).HasColumnName("set_id");

        builder.Property(c => c.Name).HasColumnName("name");
        builder.Property(c => c.Bits).HasColumnName("bits");
        builder.Property(c => c.Access).HasColumnName("access").HasConversion<NameConverter<RegisterAccess>>();
        builder.Property(c => c.Description).HasColumnName("description");
        builder.Property(c => c.Misc).HasColumnName("misc");

        builder.Property<long?>(FieldSetEntryConfiguration.FieldSetId).HasColumnName("field_set_id");
        builder.HasOne(c => c.FieldSet).WithMany().HasForeignKey(FieldSetEntryConfiguration.FieldSetId);

        builder.Property<long>(ReadRegisterId).HasColumnName("read_register_id");
        builder.HasOne(c => c.Read).WithMany().HasForeignKey(ReadRegisterId);

        // the writes in order come from the links; the field behind Writes is a cache, not a navigation
        builder.Ignore(c => c.Writes);
        builder.HasMany(c => c.WriteLinks).WithOne().HasForeignKey(CompoundId);
    }
}
