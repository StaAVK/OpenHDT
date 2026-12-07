using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class RegisterEntryConfiguration : IEntityTypeConfiguration<RegisterEntry>
{
    public const string RegisterId = "RegisterId";

    public void Configure(EntityTypeBuilder<RegisterEntry> builder)
    {
        builder.ToTable("register");
        builder.Property<long>(RegisterDatabaseContext.Id).HasColumnName("id");
        builder.HasKey(RegisterDatabaseContext.Id);
        builder.Property<long>(RegisterSetContentConfiguration.SetId).HasColumnName("set_id");

        builder.Property(r => r.Space).HasColumnName("space").HasConversion<NameConverter<RegisterSpace>>();
        builder.Property(r => r.Address).HasColumnName("address").HasConversion<UInt64Converter>();
        builder.Property(r => r.Name).HasColumnName("name");
        builder.Property(r => r.Bits).HasColumnName("bits");
        builder.Property(r => r.Access).HasColumnName("access").HasConversion<NameConverter<RegisterAccess>>();
        builder.Property(r => r.Description).HasColumnName("description");

        builder.Property<long?>(FieldSetEntryConfiguration.FieldSetId).HasColumnName("field_set_id");
        builder.HasOne(r => r.FieldSet).WithMany().HasForeignKey(FieldSetEntryConfiguration.FieldSetId);
    }
}
