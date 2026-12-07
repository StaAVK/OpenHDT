using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class CacheArrayEntryConfiguration : IEntityTypeConfiguration<CacheArrayEntry>
{
    private const string AddressId = "AddressCombinationId";

    private const string DataId = "DataCombinationId";

    public void Configure(EntityTypeBuilder<CacheArrayEntry> builder)
    {
        builder.ToTable("cache_array");
        builder.Property<long>(RegisterDatabaseContext.Id).HasColumnName("id");
        builder.HasKey(RegisterDatabaseContext.Id);
        builder.Property<long>(RegisterSetContentConfiguration.SetId).HasColumnName("set_id");

        builder.Property(a => a.Name).HasColumnName("name");
        builder.Property(a => a.ArrayId).HasColumnName("array_id");
        builder.Property(a => a.Indexes).HasColumnName("indexes");

        builder.Property<long>(AddressId).HasColumnName("address_combination_id");
        builder.HasOne(a => a.Address).WithMany().HasForeignKey(AddressId);

        builder.Property<long>(DataId).HasColumnName("data_combination_id");
        builder.HasOne(a => a.Data).WithMany().HasForeignKey(DataId);
    }
}
