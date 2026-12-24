using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Spectra.Domain.Entities;
using Spectra.Domain.Enums;
using Spectra.Domain.Interfaces;
using Spectra.Domain.Models;
using Spectra.Infrastructure.Services.Utilities;

namespace Spectra.Infrastructure.Services;

public class VisitArchivingWorker(
    ILogger<VisitArchivingWorker> logger,
    IServiceScopeFactory scopeFactory,
    IHostEnvironment? hostEnvironment = null) : BackgroundService
{
    public const int VisitsBatchSize = 1000;
    public const int SameDayUrlsBatchSize = 50;
    public const int UserHistoryLookbackDays = 60;
    private static readonly TimeSpan ScheduledTimeOfDayUtc = TimeSpan.FromMinutes(15);

    public static DateTime GetNextScheduledRunUtc(DateTime afterUtc)
    {
        var todayRunUtc = DateTime.SpecifyKind(afterUtc.Date, DateTimeKind.Utc).Add(ScheduledTimeOfDayUtc);
        return afterUtc < todayRunUtc ? todayRunUtc : todayRunUtc.AddDays(1);
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("VisitArchivingWorker started.");

        try
        {
            if (hostEnvironment?.IsDevelopment() == true)
            {
                await RunArchivingCycleAsync(stoppingToken);
            }

            var nextRunUtc = GetNextScheduledRunUtc(DateTime.UtcNow);

            while (!stoppingToken.IsCancellationRequested)
            {
                var delay = nextRunUtc - DateTime.UtcNow;
                if (delay > TimeSpan.Zero)
                {
                    logger.LogInformation("Next visit archiving run scheduled at {NextRunUtc:O}.", nextRunUtc);
                    await Task.Delay(delay, stoppingToken);
                }

                await RunArchivingCycleAsync(stoppingToken);

                var referenceUtc = DateTime.UtcNow > nextRunUtc ? DateTime.UtcNow : nextRunUtc;
                nextRunUtc = GetNextScheduledRunUtc(referenceUtc);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }

        logger.LogInformation("VisitArchivingWorker stopped.");
    }

    private async Task RunArchivingCycleAsync(CancellationToken stoppingToken)
    {
        try
        {
            using var scope = scopeFactory.CreateScope();
            var subscriptionPlanRepository = scope.ServiceProvider.GetRequiredService<ISubscriptionPlanRepository>();
            var urlVisitRepository = scope.ServiceProvider.GetRequiredService<IUrlVisitRepository>();
            var dailyStatisticsRepository = scope.ServiceProvider.GetRequiredService<IUrlDailyStatisticsRepository>();

            var totalArchivedVisits = await ArchiveExpiredVisitsAsync(
                subscriptionPlanRepository,
                urlVisitRepository,
                dailyStatisticsRepository,
                DateTime.UtcNow,
                stoppingToken);

            if (totalArchivedVisits > 0)
            {
                logger.LogInformation("Archived {TotalArchivedVisits} outdated URL visits.", totalArchivedVisits);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Error occurred while archiving outdated URL visits.");
        }
    }

    public static async Task<int> ArchiveExpiredVisitsAsync(
        ISubscriptionPlanRepository subscriptionPlanRepository,
        IUrlVisitRepository urlVisitRepository,
        IUrlDailyStatisticsRepository dailyStatisticsRepository,
        DateTime nowUtc,
        CancellationToken cancellationToken)
    {
        var defaultPlan = await subscriptionPlanRepository.GetDefaultSubscriptionPlanAsync(cancellationToken);
        var defaultRetentionDays = defaultPlan?.AnalyticsRetentionDays ?? 0;

        var totalArchivedVisits = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var expiredVisits = await urlVisitRepository.GetExpiredVisitsBatchAsync(
                defaultRetentionDays,
                nowUtc,
                VisitsBatchSize,
                cancellationToken);

            if (expiredVisits.Count == 0)
            {
                break;
            }

            var firstDate = DateOnly.FromDateTime(expiredVisits[0].CreatedAt);
            var lastDate = DateOnly.FromDateTime(expiredVisits[^1].CreatedAt);

            if (expiredVisits.Count < VisitsBatchSize)
            {
                totalArchivedVisits += await ArchiveCompleteVisitsSliceAsync(
                    expiredVisits,
                    dailyStatisticsRepository,
                    cancellationToken);
                break;
            }

            if (firstDate < lastDate)
            {
                // Since expiredVisits is ordered by CreatedAt ASC, every day strictly earlier than lastDate is 100% present.
                var completeDaysVisits = expiredVisits
                    .Where(uv => DateOnly.FromDateTime(uv.CreatedAt) < lastDate)
                    .ToList();

                totalArchivedVisits += await ArchiveCompleteVisitsSliceAsync(
                    completeDaysVisits,
                    dailyStatisticsRepository,
                    cancellationToken);
                continue;
            }

            // All VisitsBatchSize items belong to the same UTC date (firstDate == lastDate).
            // Stream complete full-day visits for a bounded batch of UrlIds so no (UrlId, Date) is ever split across Other bucketing.
            var targetUrlIds = expiredVisits
                .Select(uv => uv.UrlId)
                .Distinct()
                .Take(SameDayUrlsBatchSize)
                .ToList();

            var archivedOnSingleDate = await ArchiveFullDayForUrlsAsync(
                targetUrlIds,
                firstDate,
                urlVisitRepository,
                dailyStatisticsRepository,
                cancellationToken);

            if (archivedOnSingleDate == 0)
            {
                break;
            }

            totalArchivedVisits += archivedOnSingleDate;
        }

        return totalArchivedVisits;
    }

    private static async Task<int> ArchiveCompleteVisitsSliceAsync(
        IReadOnlyCollection<UrlVisit> completeVisits,
        IUrlDailyStatisticsRepository dailyStatisticsRepository,
        CancellationToken cancellationToken)
    {
        if (completeVisits.Count == 0)
        {
            return 0;
        }

        var accumulators = new Dictionary<(Guid UrlId, DateOnly Date), DayAccumulator>();
        var visitIds = new List<Guid>(completeVisits.Count);

        foreach (var visit in completeVisits)
        {
            var key = (visit.UrlId, DateOnly.FromDateTime(visit.CreatedAt));
            if (!accumulators.TryGetValue(key, out var accumulator))
            {
                accumulator = new DayAccumulator();
                accumulators[key] = accumulator;
            }

            accumulator.AddVisit(visit);
            visitIds.Add(visit.Id);
        }

        await CommitAccumulatorsAsync(accumulators, visitIds, dailyStatisticsRepository, cancellationToken);
        return visitIds.Count;
    }

    private static async Task<int> ArchiveFullDayForUrlsAsync(
        IReadOnlyCollection<Guid> targetUrlIds,
        DateOnly targetDateUtc,
        IUrlVisitRepository urlVisitRepository,
        IUrlDailyStatisticsRepository dailyStatisticsRepository,
        CancellationToken cancellationToken)
    {
        var accumulators = new Dictionary<(Guid UrlId, DateOnly Date), DayAccumulator>(targetUrlIds.Count);
        var visitIds = new List<Guid>(VisitsBatchSize);
        var skip = 0;

        while (!cancellationToken.IsCancellationRequested)
        {
            var page = await urlVisitRepository.GetVisitsForUrlsOnDateBatchAsync(
                targetUrlIds,
                targetDateUtc,
                skip,
                VisitsBatchSize,
                cancellationToken);

            if (page.Count == 0)
            {
                break;
            }

            foreach (var visit in page)
            {
                var key = (visit.UrlId, targetDateUtc);
                if (!accumulators.TryGetValue(key, out var accumulator))
                {
                    accumulator = new DayAccumulator();
                    accumulators[key] = accumulator;
                }

                accumulator.AddVisit(visit);
                visitIds.Add(visit.Id);
            }

            if (page.Count < VisitsBatchSize)
            {
                break;
            }

            skip += page.Count;
        }

        if (visitIds.Count == 0)
        {
            return 0;
        }

        await CommitAccumulatorsAsync(accumulators, visitIds, dailyStatisticsRepository, cancellationToken);
        return visitIds.Count;
    }

    private static async Task CommitAccumulatorsAsync(
        Dictionary<(Guid UrlId, DateOnly Date), DayAccumulator> accumulators,
        IReadOnlyCollection<Guid> visitIds,
        IUrlDailyStatisticsRepository dailyStatisticsRepository,
        CancellationToken cancellationToken)
    {
        var rawIncrements = accumulators
            .Select(kv => kv.Value.ToIncrement(kv.Key.UrlId, kv.Key.Date))
            .ToList();

        var urlIds = rawIncrements.Select(i => i.UrlId).Distinct().ToList();
        var dates = rawIncrements.Select(i => i.Date).Distinct().ToList();
        var minDate = dates.Min();
        var historySinceDate = minDate.AddDays(-UserHistoryLookbackDays);

        var bucketingContext = await dailyStatisticsRepository.GetMetricBucketingContextAsync(
            urlIds,
            dates,
            historySinceDate,
            cancellationToken);

        var bucketedIncrements = DailyMetricBucketer.ApplyBucketing(rawIncrements, bucketingContext);

        await dailyStatisticsRepository.ArchiveVisitsBatchAsync(
            bucketedIncrements,
            visitIds,
            cancellationToken);
    }

    // Aggregates total visits and normalized metric counts in memory for a single (UrlId, Date),
    // avoiding duplicated grouping logic across single-batch slices and multi-page full-day streaming.
    private sealed class DayAccumulator
    {
        private int _totalVisits;
        private readonly Dictionary<(MetricDimension Dimension, string Value), int> _metrics = new();

        public void AddVisit(UrlVisit visit)
        {
            _totalVisits++;

            Increment(MetricDimension.Country, MetricValueNormalizer.Normalize(visit.Country));
            Increment(MetricDimension.Device, DeviceNormalizer.Normalize(visit.DeviceType));
            Increment(MetricDimension.Referrer, ReferrerNormalizer.Normalize(visit.Referrer));
            Increment(MetricDimension.Browser, BrowserNormalizer.Normalize(visit.Browser));
        }

        public DailyStatisticsIncrement ToIncrement(Guid urlId, DateOnly date)
        {
            var metrics = _metrics
                .Select(kv => new DailyMetricIncrement(kv.Key.Dimension, kv.Key.Value, kv.Value))
                .ToList();

            return new DailyStatisticsIncrement(urlId, date, _totalVisits, metrics);
        }

        private void Increment(MetricDimension dimension, string value)
        {
            var key = (dimension, value);
            _metrics[key] = _metrics.TryGetValue(key, out var existing) ? existing + 1 : 1;
        }
    }
}
