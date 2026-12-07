using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class CombinationPartConfiguration : IEntityTypeConfiguration<CombinationPart>
{
    public void Configure(EntityTypeBuilder<CombinationPart> builder)
    {
        builder.ToTable("combination_part");
        builder.Property<long>(CombinationEntryConfiguration.CombinationId).HasColumnName("combination_id");
        builder.Property(p => p.Position).HasColumnName("position");
        builder.HasKey(CombinationEntryConfiguration.CombinationId, nameof(CombinationPart.Position));

        builder.Property<long>(RegisterEntryConfiguration.RegisterId).HasColumnName("register_id");
        builder.HasOne(p => p.Register).WithMany().HasForeignKey(RegisterEntryConfiguration.RegisterId);
    }
}
