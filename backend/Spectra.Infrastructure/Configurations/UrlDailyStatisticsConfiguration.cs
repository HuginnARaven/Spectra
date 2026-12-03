using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Spectra.Domain.Entities;

namespace Spectra.Infrastructure.Data.Configurations;

public class UrlDailyStatisticsConfiguration : IEntityTypeConfiguration<UrlDailyStatistics>
{
    public void Configure(EntityTypeBuilder<UrlDailyStatistics> builder)
    {
        builder.HasKey(uds => uds.Id);

        builder.Property(uds => uds.Date)
            .IsRequired();

        builder.Property(uds => uds.TotalVisits)
            .IsRequired();

        builder.ToTable(t =>
        {
            t.HasCheckConstraint("CK_UrlDailyStatistics_TotalVisits_Min", "\"TotalVisits\" >= 0");
        });
        
        builder.HasIndex(uds => new { uds.UrlId, uds.Date })
            .IsUnique();

        builder.HasOne(uds => uds.Url)
            .WithMany(u => u.DailyStatistics)
            .HasForeignKey(uds => uds.UrlId)
            .OnDelete(DeleteBehavior.Cascade);

        builder.HasMany(uds => uds.Metrics)
            .WithOne(m => m.DailyStatistics)
            .HasForeignKey(m => m.UrlDailyStatisticsId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}