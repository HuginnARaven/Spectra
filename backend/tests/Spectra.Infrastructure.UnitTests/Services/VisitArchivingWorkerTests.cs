using FluentAssertions;
using Moq;
using Spectra.Domain.Entities;
using Spectra.Domain.Enums;
using Spectra.Domain.Interfaces;
using Spectra.Domain.Models;
using Spectra.Infrastructure.Services;

namespace Spectra.Infrastructure.UnitTests.Services;

public class VisitArchivingWorkerTests
{
    [Fact]
    public async Task ArchiveExpiredVisitsAsync_WhenBatchSpansMultipleDaysAndHitsBatchLimit_ShouldDeferPartialLastDayToNextBatch()
    {
        var urlId = Guid.NewGuid();
        var nowUtc = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        var day1 = new DateTime(2026, 12, 10, 10, 0, 0, DateTimeKind.Utc);
        var day2 = new DateTime(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc);

        // Day 1 has 999 visits; Day 2 has 3 visits from "Japan" split across Batch 1 (1 visit) and Batch 2 (2 visits),
        // plus 2 noise countries (1 visit each) in Batch 2.
        // If Day 2 were split across batches, Japan's 1st visit could be bucketed independently from its remaining 2 visits!
        var allVisits = new List<UrlVisit>();
        for (var i = 0; i < 999; i++)
        {
            allVisits.Add(CreateVisit(urlId, day1.AddSeconds(i), "Ukraine"));
        }

        allVisits.Add(CreateVisit(urlId, day2.AddMinutes(1), "Japan"));
        allVisits.Add(CreateVisit(urlId, day2.AddMinutes(2), "Japan"));
        allVisits.Add(CreateVisit(urlId, day2.AddMinutes(3), "Japan"));
        allVisits.Add(CreateVisit(urlId, day2.AddMinutes(4), "NoiseA"));
        allVisits.Add(CreateVisit(urlId, day2.AddMinutes(5), "NoiseB"));

        var planRepo = new Mock<ISubscriptionPlanRepository>();
        planRepo.Setup(r => r.GetDefaultSubscriptionPlanAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionPlan { AnalyticsRetentionDays = 7 });

        var visitRepo = new Mock<IUrlVisitRepository>();
        visitRepo.Setup(r => r.GetExpiredVisitsBatchAsync(7, nowUtc, VisitArchivingWorker.VisitsBatchSize, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => allVisits
                .OrderBy(v => v.CreatedAt)
                .ThenBy(v => v.Id)
                .Take(VisitArchivingWorker.VisitsBatchSize)
                .ToList());

        var archivedIncrements = new List<DailyStatisticsIncrement>();
        var statsRepo = new Mock<IUrlDailyStatisticsRepository>();
        statsRepo.Setup(r => r.GetMetricBucketingContextAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<IReadOnlyCollection<DateOnly>>(),
                It.IsAny<DateOnly>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(MetricBucketingContext.Empty);

        statsRepo.Setup(r => r.ArchiveVisitsBatchAsync(
                It.IsAny<IReadOnlyCollection<DailyStatisticsIncrement>>(),
                It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyCollection<DailyStatisticsIncrement>, IReadOnlyCollection<Guid>, CancellationToken>((incs, ids, _) =>
            {
                archivedIncrements.AddRange(incs);
                var idSet = ids.ToHashSet();
                allVisits.RemoveAll(v => idSet.Contains(v.Id));
            })
            .Returns(Task.CompletedTask);

        var totalArchived = await VisitArchivingWorker.ArchiveExpiredVisitsAsync(
            planRepo.Object,
            visitRepo.Object,
            statsRepo.Object,
            nowUtc,
            CancellationToken.None);

        totalArchived.Should().Be(1004);
        allVisits.Should().BeEmpty();

        archivedIncrements.Should().HaveCount(2);
        var day2Result = archivedIncrements.Single(i => i.Date == DateOnly.FromDateTime(day2));
        day2Result.TotalVisits.Should().Be(5);

        var day2Countries = day2Result.Metrics.Where(m => m.Dimension == MetricDimension.Country).ToList();
        day2Countries.Should().BeEquivalentTo([
            new DailyMetricIncrement(MetricDimension.Country, "Japan", 3),
            new DailyMetricIncrement(MetricDimension.Country, "Other", 2)
        ]);
    }

    [Fact]
    public async Task ArchiveExpiredVisitsAsync_WhenSingleDayExceedsBatchSize_ShouldStreamEntireDayBeforeBucketing()
    {
        var urlId = Guid.NewGuid();
        var nowUtc = new DateTime(2026, 12, 22, 12, 0, 0, DateTimeKind.Utc);
        var singleDay = new DateTime(2026, 12, 10, 1, 0, 0, DateTimeKind.Utc);
        var singleDateOnly = DateOnly.FromDateTime(singleDay);

        // 1,200 visits on the SAME day:
        // First 1,000 include 999 unique noise countries + 1 visit from "Canada".
        // Remaining 200 include 2 more visits from "Canada" + 198 noise countries.
        // Across the full day, Canada has 3 visits (>= 2) and must NOT be lost into "Other"!
        var allVisits = new List<UrlVisit>();
        for (var i = 0; i < 999; i++)
        {
            allVisits.Add(CreateVisit(urlId, singleDay.AddSeconds(i), $"Noise_{i:D4}"));
        }

        allVisits.Add(CreateVisit(urlId, singleDay.AddSeconds(999), "Canada"));
        allVisits.Add(CreateVisit(urlId, singleDay.AddSeconds(1000), "Canada"));
        allVisits.Add(CreateVisit(urlId, singleDay.AddSeconds(1001), "Canada"));

        for (var i = 1002; i < 1200; i++)
        {
            allVisits.Add(CreateVisit(urlId, singleDay.AddSeconds(i), $"Noise_{i:D4}"));
        }

        var planRepo = new Mock<ISubscriptionPlanRepository>();
        planRepo.Setup(r => r.GetDefaultSubscriptionPlanAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SubscriptionPlan { AnalyticsRetentionDays = 7 });

        var visitRepo = new Mock<IUrlVisitRepository>();
        visitRepo.Setup(r => r.GetExpiredVisitsBatchAsync(7, nowUtc, VisitArchivingWorker.VisitsBatchSize, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => allVisits
                .OrderBy(v => v.CreatedAt)
                .ThenBy(v => v.Id)
                .Take(VisitArchivingWorker.VisitsBatchSize)
                .ToList());

        visitRepo.Setup(r => r.GetVisitsForUrlsOnDateBatchAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(),
                singleDateOnly,
                It.IsAny<int>(),
                VisitArchivingWorker.VisitsBatchSize,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync((IReadOnlyCollection<Guid> urlIds, DateOnly date, int skip, int take, CancellationToken _) =>
                allVisits
                    .Where(v => urlIds.Contains(v.UrlId) && DateOnly.FromDateTime(v.CreatedAt) == date)
                    .OrderBy(v => v.CreatedAt)
                    .ThenBy(v => v.Id)
                    .Skip(skip)
                    .Take(take)
                    .ToList());

        var archivedIncrements = new List<DailyStatisticsIncrement>();
        var statsRepo = new Mock<IUrlDailyStatisticsRepository>();
        statsRepo.Setup(r => r.GetMetricBucketingContextAsync(
                It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<IReadOnlyCollection<DateOnly>>(),
                It.IsAny<DateOnly>(),
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(MetricBucketingContext.Empty);

        statsRepo.Setup(r => r.ArchiveVisitsBatchAsync(
                It.IsAny<IReadOnlyCollection<DailyStatisticsIncrement>>(),
                It.IsAny<IReadOnlyCollection<Guid>>(),
                It.IsAny<CancellationToken>()))
            .Callback<IReadOnlyCollection<DailyStatisticsIncrement>, IReadOnlyCollection<Guid>, CancellationToken>((incs, ids, _) =>
            {
                archivedIncrements.AddRange(incs);
                var idSet = ids.ToHashSet();
                allVisits.RemoveAll(v => idSet.Contains(v.Id));
            })
            .Returns(Task.CompletedTask);

        var totalArchived = await VisitArchivingWorker.ArchiveExpiredVisitsAsync(
            planRepo.Object,
            visitRepo.Object,
            statsRepo.Object,
            nowUtc,
            CancellationToken.None);

        totalArchived.Should().Be(1200);
        allVisits.Should().BeEmpty();

        archivedIncrements.Should().ContainSingle();
        var dayResult = archivedIncrements[0];
        dayResult.TotalVisits.Should().Be(1200);

        var countries = dayResult.Metrics.Where(m => m.Dimension == MetricDimension.Country).ToList();
        countries.Should().BeEquivalentTo([
            new DailyMetricIncrement(MetricDimension.Country, "Canada", 3),
            new DailyMetricIncrement(MetricDimension.Country, "Other", 1197)
        ]);
    }

    [Theory]
    [InlineData("2026-12-24T00:00:00Z", "2026-12-24T00:15:00Z")]
    [InlineData("2026-12-24T00:14:59Z", "2026-12-24T00:15:00Z")]
    [InlineData("2026-12-24T00:15:00Z", "2026-12-25T00:15:00Z")]
    [InlineData("2026-12-24T15:30:00Z", "2026-12-25T00:15:00Z")]
    public void GetNextScheduledRunUtc_ShouldReturnNext0015Utc(string afterIso, string expectedIso)
    {
        var afterUtc = DateTime.Parse(afterIso, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);
        var expectedUtc = DateTime.Parse(expectedIso, null, System.Globalization.DateTimeStyles.AdjustToUniversal | System.Globalization.DateTimeStyles.AssumeUniversal);

        var nextRunUtc = VisitArchivingWorker.GetNextScheduledRunUtc(afterUtc);

        nextRunUtc.Should().Be(expectedUtc);
        nextRunUtc.Kind.Should().Be(DateTimeKind.Utc);
    }

    private static UrlVisit CreateVisit(Guid urlId, DateTime createdAtUtc, string country)
    {
        return new UrlVisit
        {
            Id = Guid.NewGuid(),
            UrlId = urlId,
            CreatedAt = createdAtUtc,
            IpAddress = "8.8.8.8",
            Country = country,
            DeviceType = "Desktop",
            Browser = "Chrome",
            Referrer = "Direct"
        };
    }
}
