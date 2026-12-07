using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using OpenHdt.Database.Model;

namespace OpenHdt.Database.Mapping;

internal sealed class SourceInfoConfiguration : IEntityTypeConfiguration<SourceInfo>
{
    public void Configure(EntityTypeBuilder<SourceInfo> builder)
    {
        builder.ToTable("source");
        builder.Property<long>(RegisterDatabaseContext.Id).HasColumnName("id");
        builder.HasKey(RegisterDatabaseContext.Id);

        builder.Property(s => s.Tool).HasColumnName("tool");
        builder.Property(s => s.File).HasColumnName("file");
        builder.Property(s => s.Sha256).HasColumnName("sha256");
        builder.Property(s => s.Converter).HasColumnName("converter");
        builder.Property(s => s.ConvertedAt).HasColumnName("converted_at").HasConversion<TimestampConverter>();
    }
}
