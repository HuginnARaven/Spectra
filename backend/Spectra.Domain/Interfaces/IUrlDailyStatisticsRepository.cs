using Spectra.Domain.Models;

namespace Spectra.Domain.Interfaces;

public interface IUrlDailyStatisticsRepository
{
    Task IncrementBatchAsync(
        IReadOnlyCollection<DailyStatisticsIncrement> increments,
        CancellationToken cancellationToken = default);

    Task ArchiveVisitsBatchAsync(
        IReadOnlyCollection<DailyStatisticsIncrement> increments,
        IReadOnlyCollection<Guid> archivedVisitIds,
        CancellationToken cancellationToken = default);

    Task<MetricBucketingContext> GetMetricBucketingContextAsync(
        IReadOnlyCollection<Guid> urlIds,
        IReadOnlyCollection<DateOnly> dates,
        DateOnly userHistorySinceDate,
        CancellationToken cancellationToken = default);
}
