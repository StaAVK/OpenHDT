using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class CompoundWriteConfiguration : IEntityTypeConfiguration<CompoundWrite>
{
    public void Configure(EntityTypeBuilder<CompoundWrite> builder)
    {
        builder.ToTable("compound_write");
        builder.Property<long>(CompoundEntryConfiguration.CompoundId).HasColumnName("compound_id");
        builder.Property(w => w.Position).HasColumnName("position");
        builder.HasKey(CompoundEntryConfiguration.CompoundId, nameof(CompoundWrite.Position));

        builder.Property<long>(RegisterEntryConfiguration.RegisterId).HasColumnName("register_id");
        builder.HasOne(w => w.Register).WithMany().HasForeignKey(RegisterEntryConfiguration.RegisterId);
    }
}
