using Microsoft.EntityFrameworkCore;
using Spectra.Domain.Entities;
using Spectra.Domain.Enums;
using Spectra.Domain.Interfaces;
using Spectra.Domain.Models;
using Spectra.Infrastructure.Data;
using Spectra.Infrastructure.Services.Utilities;

namespace Spectra.Infrastructure.Repositories;

public class UrlDailyStatisticsRepository(AppDbContext context) : IUrlDailyStatisticsRepository
{
    private const int DeleteVisitIdsChunkSize = 5000;

    public async Task IncrementBatchAsync(
        IReadOnlyCollection<DailyStatisticsIncrement> increments,
        CancellationToken cancellationToken = default)
    {
        if (increments.Count == 0)
        {
            return;
        }

        try
        {
            await StageIncrementsAsync(increments, DateTime.UtcNow, cancellationToken);
            await context.SaveChangesAsync(cancellationToken);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    public async Task ArchiveVisitsBatchAsync(
        IReadOnlyCollection<DailyStatisticsIncrement> increments,
        IReadOnlyCollection<Guid> archivedVisitIds,
        CancellationToken cancellationToken = default)
    {
        if (increments.Count == 0 && archivedVisitIds.Count == 0)
        {
            return;
        }

        // If EnableRetryOnFailure() is enabled on DbContext, wrap transaction in context.Database.CreateExecutionStrategy().ExecuteAsync(...)
        try
        {
            await using var transaction = await context.Database.BeginTransactionAsync(cancellationToken);

            if (increments.Count > 0)
            {
                await StageIncrementsAsync(increments, DateTime.UtcNow, cancellationToken);
                await context.SaveChangesAsync(cancellationToken);
            }

            if (archivedVisitIds.Count > 0)
            {
                foreach (var idChunk in archivedVisitIds.Chunk(DeleteVisitIdsChunkSize))
                {
                    await context.UrlVisits
                        .Where(uv => idChunk.Contains(uv.Id))
                        .ExecuteDeleteAsync(cancellationToken);
                }
            }

            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            context.ChangeTracker.Clear();
        }
    }

    public async Task<MetricBucketingContext> GetMetricBucketingContextAsync(
        IReadOnlyCollection<Guid> urlIds,
        IReadOnlyCollection<DateOnly> dates,
        DateOnly userHistorySinceDate,
        CancellationToken cancellationToken = default)
    {
        if (urlIds.Count == 0)
        {
            return MetricBucketingContext.Empty;
        }

        var uniqueUrlIds = urlIds.Distinct().ToList();
        var uniqueDates = dates.Distinct().ToList();

        var urlOwners = await context.Urls
            .AsNoTracking()
            .Where(u => uniqueUrlIds.Contains(u.Id))
            .Select(u => new { u.Id, u.UserId })
            .ToDictionaryAsync(u => u.Id, u => u.UserId, cancellationToken);

        var ownerUserIds = urlOwners.Values.Distinct().ToList();
        
        List<HistoricalMetricCount> userHistoricalTotals = [];
        if (ownerUserIds.Count > 0)
        {
            userHistoricalTotals = await context.UrlDailyMetrics
                .AsNoTracking()
                .Where(m => ownerUserIds.Contains(m.DailyStatistics!.Url!.UserId) &&
                            m.DailyStatistics.Date >= userHistorySinceDate &&
                            (m.Dimension == MetricDimension.Country || m.Dimension == MetricDimension.Referrer) &&
                            m.Value != MetricValueNormalizer.OtherValue &&
                            m.Value != MetricValueNormalizer.UnknownValue &&
                            m.Value != ReferrerNormalizer.DirectValue)
                .GroupBy(m => new { m.DailyStatistics!.Url!.UserId, m.Dimension, m.Value })
                .Select(g => new HistoricalMetricCount(
                    g.Key.UserId,
                    g.Key.Dimension,
                    g.Key.Value,
                    g.Sum(x => x.VisitsCount)))
                .ToListAsync(cancellationToken);
        }

        var urlHistoricalTotals = await context.UrlDailyMetrics
            .AsNoTracking()
            .Where(m => uniqueUrlIds.Contains(m.DailyStatistics!.UrlId) &&
                        (m.Dimension == MetricDimension.Country || m.Dimension == MetricDimension.Referrer) &&
                        m.Value != MetricValueNormalizer.OtherValue &&
                        m.Value != MetricValueNormalizer.UnknownValue &&
                        m.Value != ReferrerNormalizer.DirectValue)
            .GroupBy(m => new { m.DailyStatistics!.UrlId, m.Dimension, m.Value })
            .Select(g => new HistoricalMetricCount(
                g.Key.UrlId,
                g.Key.Dimension,
                g.Key.Value,
                g.Sum(x => x.VisitsCount)))
            .ToListAsync(cancellationToken);

        List<ExistingOtherMetricKey> existingOtherMetrics = [];
        if (uniqueDates.Count > 0)
        {
            existingOtherMetrics = await context.UrlDailyMetrics
                .AsNoTracking()
                .Where(m => uniqueUrlIds.Contains(m.DailyStatistics!.UrlId) &&
                            uniqueDates.Contains(m.DailyStatistics.Date) &&
                            m.Value == MetricValueNormalizer.OtherValue)
                .Select(m => new ExistingOtherMetricKey(
                    m.DailyStatistics!.UrlId,
                    m.DailyStatistics.Date,
                    m.Dimension))
                .ToListAsync(cancellationToken);
        }

        return new MetricBucketingContext(
            urlOwners,
            userHistoricalTotals,
            urlHistoricalTotals,
            existingOtherMetrics);
    }

    private async Task StageIncrementsAsync(
        IReadOnlyCollection<DailyStatisticsIncrement> increments,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var batchUrlIds = increments.Select(i => i.UrlId).Distinct().ToList();
        var batchDates = increments.Select(i => i.Date).Distinct().ToList();

        var existingStatsMap = await context.UrlDailyStatistics
            .Include(uds => uds.Metrics)
            .Where(uds => batchUrlIds.Contains(uds.UrlId) && batchDates.Contains(uds.Date))
            .ToDictionaryAsync(uds => (uds.UrlId, uds.Date), cancellationToken);

        foreach (var increment in increments)
        {
            if (existingStatsMap.TryGetValue((increment.UrlId, increment.Date), out var existingStat))
            {
                existingStat.TotalVisits += increment.TotalVisits;
                existingStat.UpdatedAt = nowUtc;

                var existingMetricsMap = existingStat.Metrics
                    .ToDictionary(m => (m.Dimension, m.Value));

                foreach (var metric in increment.Metrics)
                {
                    if (existingMetricsMap.TryGetValue((metric.Dimension, metric.Value), out var existingMetric))
                    {
                        existingMetric.VisitsCount += metric.Count;
                        existingMetric.UpdatedAt = nowUtc;
                    }
                    else
                    {
                        var newMetric = new UrlDailyMetric
                        {
                            UrlDailyStatisticsId = existingStat.Id,
                            Dimension = metric.Dimension,
                            Value = metric.Value,
                            VisitsCount = metric.Count
                        };

                        existingStat.Metrics.Add(newMetric);
                        context.UrlDailyMetrics.Add(newMetric);
                        existingMetricsMap[(metric.Dimension, metric.Value)] = newMetric;
                    }
                }
            }
            else
            {
                var newStat = new UrlDailyStatistics
                {
                    UrlId = increment.UrlId,
                    Date = increment.Date,
                    TotalVisits = increment.TotalVisits
                };

                foreach (var metric in increment.Metrics)
                {
                    newStat.Metrics.Add(new UrlDailyMetric
                    {
                        UrlDailyStatisticsId = newStat.Id,
                        Dimension = metric.Dimension,
                        Value = metric.Value,
                        VisitsCount = metric.Count
                    });
                }

                context.UrlDailyStatistics.Add(newStat);
                existingStatsMap[(increment.UrlId, increment.Date)] = newStat;
            }
        }
    }
}
