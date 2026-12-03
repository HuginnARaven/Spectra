using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spectra.Domain.Entities;

namespace Spectra.Infrastructure.Data.Configurations;

public class UrlDailyMetricConfiguration : IEntityTypeConfiguration<UrlDailyMetric>
{
    public void Configure(EntityTypeBuilder<UrlDailyMetric> builder)
    {
        builder.HasKey(m => m.Id);

        builder.Property(m => m.Dimension)
            .IsRequired()
            .HasConversion<string>()
            .HasMaxLength(32);

        builder.Property(m => m.Value)
            .IsRequired()
            .HasMaxLength(512);

        builder.Property(m => m.VisitsCount)
            .IsRequired();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_UrlDailyMetrics_VisitsCount_Min", "\"VisitsCount\" >= 0");
        });


        builder.HasIndex(m => new { m.UrlDailyStatisticsId, m.Dimension, m.Value })
            .IsUnique();
    }
}