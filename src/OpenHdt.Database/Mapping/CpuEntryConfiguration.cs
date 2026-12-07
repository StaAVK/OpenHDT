using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class CpuEntryConfiguration : IEntityTypeConfiguration<CpuEntry>
{
    /// <summary>The source of a CPU: the writer sets it, the model has no reference to it.</summary>
    public const string SourceId = "SourceId";

    public void Configure(EntityTypeBuilder<CpuEntry> builder)
    {
        builder.ToTable("cpu");
        builder.Property(c => c.Idcode).HasColumnName("idcode").HasConversion<UInt32Converter>();
        builder.Property(c => c.IdcodeMask).HasColumnName("idcode_mask").HasConversion<UInt32Converter>();
        builder.HasKey(c => new { c.Idcode, c.IdcodeMask });

        builder.Property(c => c.Name).HasColumnName("name");
        builder.Property(c => c.FrameBits).HasColumnName("frame");
        builder.Property(c => c.IrBits).HasColumnName("ir_bits");
        builder.Property(c => c.Family).HasColumnName("family");

        builder.Property<long>(RegisterSetContentConfiguration.SetId).HasColumnName("set_id");
        builder.HasOne(c => c.Set).WithMany().HasForeignKey(RegisterSetContentConfiguration.SetId);

        builder.Property<long>(SourceId).HasColumnName("source_id");
        builder.HasOne<SourceInfo>().WithMany().HasForeignKey(SourceId);
    }
}
