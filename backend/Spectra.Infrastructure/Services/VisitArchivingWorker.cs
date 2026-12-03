using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Spectra.Domain.Enums;
using Spectra.Domain.Interfaces;
using Spectra.Domain.Models;
using Spectra.Infrastructure.Services.Utilities;

namespace Spectra.Infrastructure.Services;

public class VisitArchivingWorker(
    ILogger<VisitArchivingWorker> logger,
    IServiceScopeFactory scopeFactory) : BackgroundService
{
    private const int VisitsBatchSize = 1000;
    private static readonly TimeSpan ExecutionInterval = TimeSpan.FromHours(24);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        logger.LogInformation("VisitArchivingWorker started.");

        using var timer = new PeriodicTimer(ExecutionInterval);

        try
        {
            do
            {
                try
                {
                    using var scope = scopeFactory.CreateScope();
                    var subscriptionPlanRepository = scope.ServiceProvider.GetRequiredService<ISubscriptionPlanRepository>();
                    var urlVisitRepository = scope.ServiceProvider.GetRequiredService<IUrlVisitRepository>();
                    var dailyStatisticsRepository = scope.ServiceProvider.GetRequiredService<IUrlDailyStatisticsRepository>();

                    var now = DateTime.UtcNow;
                    var defaultPlan = await subscriptionPlanRepository.GetDefaultSubscriptionPlanAsync(stoppingToken);
                    var defaultRetentionDays = defaultPlan?.AnalyticsRetentionDays ?? 0;

                    var totalArchivedVisits = 0;

                    while (!stoppingToken.IsCancellationRequested)
                    {
                        var expiredVisits = await urlVisitRepository.GetExpiredVisitsBatchAsync(
                            defaultRetentionDays,
                            now,
                            VisitsBatchSize,
                            stoppingToken);

                        if (expiredVisits.Count == 0)
                        {
                            break;
                        }

                        var increments = expiredVisits
                            .GroupBy(uv => (uv.UrlId, Date: DateOnly.FromDateTime(uv.CreatedAt)))
                            .Select(group => new DailyStatisticsIncrement(
                                group.Key.UrlId,
                                group.Key.Date,
                                group.Count(),
                                group
                                    .SelectMany(uv => new (MetricDimension Dimension, string Value)[]
                                    {
                                        (MetricDimension.Country, MetricValueNormalizer.Normalize(uv.Country)),
                                        (MetricDimension.Device, MetricValueNormalizer.Normalize(uv.DeviceType)),
                                        (MetricDimension.Referrer, ReferrerNormalizer.Normalize(uv.Referrer)),
                                        (MetricDimension.Browser, MetricValueNormalizer.Normalize(uv.Browser))
                                    })
                                    .GroupBy(m => (m.Dimension, m.Value))
                                    .Select(mg => new DailyMetricIncrement(mg.Key.Dimension, mg.Key.Value, mg.Count()))
                                    .ToList()))
                            .ToList();

                        var visitIds = expiredVisits.Select(uv => uv.Id).ToList();

                        await dailyStatisticsRepository.ArchiveVisitsBatchAsync(increments, visitIds, stoppingToken);

                        totalArchivedVisits += expiredVisits.Count;

                        if (expiredVisits.Count < VisitsBatchSize)
                        {
                            break;
                        }
                    }

                    if (totalArchivedVisits > 0)
                    {
                        logger.LogInformation("Archived {TotalArchivedVisits} outdated URL visits.", totalArchivedVisits);
                    }
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error occurred while archiving outdated URL visits.");
                }
            }
            while (await timer.WaitForNextTickAsync(stoppingToken));
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // Normal shutdown
        }

        logger.LogInformation("VisitArchivingWorker stopped.");
    }
}