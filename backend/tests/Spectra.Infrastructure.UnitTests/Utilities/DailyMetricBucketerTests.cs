using FluentAssertions;
using Spectra.Domain.Enums;
using Spectra.Domain.Models;
using Spectra.Infrastructure.Services.Utilities;

namespace Spectra.Infrastructure.UnitTests.Utilities;

public class DailyMetricBucketerTests
{
    [Fact]
    public void ApplyBucketing_WorstCase195UniqueCountriesAndSpamReferrers_ShouldCollapseLongTailIntoOther()
    {
        var urlId = Guid.NewGuid();
        var date = new DateOnly(2026, 12, 10);

        var metrics = new List<DailyMetricIncrement>();
        for (var i = 1; i <= 195; i++)
        {
            metrics.Add(new DailyMetricIncrement(MetricDimension.Country, $"Country_{i:D3}", 1));
            metrics.Add(new DailyMetricIncrement(MetricDimension.Referrer, $"spam-{i:D3}.example", 1));
        }

        metrics.Add(new DailyMetricIncrement(MetricDimension.Device, "Desktop", 100));
        metrics.Add(new DailyMetricIncrement(MetricDimension.Device, "Mobile", 95));
        metrics.Add(new DailyMetricIncrement(MetricDimension.Browser, "Chrome", 190));
        metrics.Add(new DailyMetricIncrement(MetricDimension.Browser, "Other", 5));

        var rawIncrement = new DailyStatisticsIncrement(urlId, date, 195, metrics);

        var result = DailyMetricBucketer.ApplyBucketing([rawIncrement], MetricBucketingContext.Empty);

        result.Should().ContainSingle();
        var day = result[0];
        day.TotalVisits.Should().Be(195);

        var countries = day.Metrics.Where(m => m.Dimension == MetricDimension.Country).ToList();
        countries.Should().ContainSingle()
            .Which.Should().Be(new DailyMetricIncrement(MetricDimension.Country, "Other", 195));

        var referrers = day.Metrics.Where(m => m.Dimension == MetricDimension.Referrer).ToList();
        referrers.Should().ContainSingle()
            .Which.Should().Be(new DailyMetricIncrement(MetricDimension.Referrer, "Other", 195));

        day.Metrics.Where(m => m.Dimension == MetricDimension.Device).Sum(m => m.Count).Should().Be(195);
        day.Metrics.Where(m => m.Dimension == MetricDimension.Browser).Sum(m => m.Count).Should().Be(195);
    }

    [Fact]
    public void ApplyBucketing_HistoricalPinnedCountryWithSingleVisit_ShouldNotBeMergedIntoOther()
    {
        var userId = Guid.NewGuid();
        var urlId = Guid.NewGuid();
        var date = new DateOnly(2026, 12, 10);

        var context = new MetricBucketingContext(
            new Dictionary<Guid, Guid> { [urlId] = userId },
            [new HistoricalMetricCount(userId, MetricDimension.Country, "Poland", 45)],
            [],
            []);

        var metrics = new List<DailyMetricIncrement>
        {
            new(MetricDimension.Country, "Poland", 1),
            new(MetricDimension.Country, "Peru", 1),
            new(MetricDimension.Country, "Chile", 1),
            new(MetricDimension.Country, "Fiji", 1)
        };

        var result = DailyMetricBucketer.ApplyBucketing(
            [new DailyStatisticsIncrement(urlId, date, 4, metrics)],
            context);

        var countries = result.Single().Metrics.Where(m => m.Dimension == MetricDimension.Country).ToList();
        countries.Should().BeEquivalentTo([
            new DailyMetricIncrement(MetricDimension.Country, "Poland", 1),
            new DailyMetricIncrement(MetricDimension.Country, "Other", 3)
        ]);
    }

    [Fact]
    public void ApplyBucketing_MultipleDaysInSameBatch_ShouldPromoteDay1WinnerToPinnedOnDay2()
    {
        var userId = Guid.NewGuid();
        var urlId = Guid.NewGuid();
        var day1 = new DateOnly(2026, 12, 10);
        var day2 = new DateOnly(2026, 12, 11);

        var context = new MetricBucketingContext(
            new Dictionary<Guid, Guid> { [urlId] = userId },
            [],
            [],
            []);

        var day1Increment = new DailyStatisticsIncrement(urlId, day1, 5, [
            new DailyMetricIncrement(MetricDimension.Country, "Ukraine", 5)
        ]);

        var day2Increment = new DailyStatisticsIncrement(urlId, day2, 4, [
            new DailyMetricIncrement(MetricDimension.Country, "Ukraine", 1),
            new DailyMetricIncrement(MetricDimension.Country, "Iceland", 1),
            new DailyMetricIncrement(MetricDimension.Country, "Malta", 1),
            new DailyMetricIncrement(MetricDimension.Country, "Cyprus", 1)
        ]);

        var result = DailyMetricBucketer.ApplyBucketing([day2Increment, day1Increment], context);

        result.Should().HaveCount(2);
        var day2Result = result.Single(r => r.Date == day2);
        day2Result.Metrics.Should().BeEquivalentTo([
            new DailyMetricIncrement(MetricDimension.Country, "Ukraine", 1),
            new DailyMetricIncrement(MetricDimension.Country, "Other", 3)
        ]);
    }

    [Fact]
    public void ApplyBucketing_MoreThan10EmergingItemsWithMultipleVisits_ShouldKeepTop10AndCollapseRest()
    {
        var urlId = Guid.NewGuid();
        var date = new DateOnly(2026, 12, 10);

        var metrics = Enumerable.Range(1, 15)
            .Select(i => new DailyMetricIncrement(MetricDimension.Referrer, $"blog-{i:D2}.org", 20 - i))
            .ToList();

        var totalVisits = metrics.Sum(m => m.Count);

        var result = DailyMetricBucketer.ApplyBucketing(
            [new DailyStatisticsIncrement(urlId, date, totalVisits, metrics)],
            MetricBucketingContext.Empty);

        var referrers = result.Single().Metrics.ToList();
        referrers.Should().HaveCount(11); // Top 10 + Other
        referrers.Sum(m => m.Count).Should().Be(totalVisits);

        var expectedOtherSum = Enumerable.Range(11, 5).Sum(i => 20 - i);
        referrers.Should().ContainSingle(m => m.Value == "Other")
            .Which.Count.Should().Be(expectedOtherSum);
    }

    [Fact]
    public void ApplyBucketing_SingleTailItemWithoutExistingOther_ShouldPreserveRealValueInsteadOfWastingRowOnOther()
    {
        var urlId = Guid.NewGuid();
        var date = new DateOnly(2026, 12, 10);

        var result = DailyMetricBucketer.ApplyBucketing(
            [
                new DailyStatisticsIncrement(urlId, date, 6, [
                    new DailyMetricIncrement(MetricDimension.Country, "United States", 5),
                    new DailyMetricIncrement(MetricDimension.Country, "Germany", 1)
                ])
            ],
            MetricBucketingContext.Empty);

        var countries = result.Single().Metrics.ToList();
        countries.Should().BeEquivalentTo([
            new DailyMetricIncrement(MetricDimension.Country, "United States", 5),
            new DailyMetricIncrement(MetricDimension.Country, "Germany", 1)
        ]);
    }

    [Fact]
    public void ApplyBucketing_BaselineReferrersAndReservedValues_ShouldRemainSeparateEvenWithOneVisit()
    {
        var urlId = Guid.NewGuid();
        var date = new DateOnly(2026, 12, 10);

        var result = DailyMetricBucketer.ApplyBucketing(
            [
                new DailyStatisticsIncrement(urlId, date, 6, [
                    new DailyMetricIncrement(MetricDimension.Referrer, "Direct", 1),
                    new DailyMetricIncrement(MetricDimension.Referrer, "Unknown", 1),
                    new DailyMetricIncrement(MetricDimension.Referrer, "google.com", 1),
                    new DailyMetricIncrement(MetricDimension.Referrer, "random-a.xyz", 1),
                    new DailyMetricIncrement(MetricDimension.Referrer, "random-b.xyz", 1),
                    new DailyMetricIncrement(MetricDimension.Referrer, "random-c.xyz", 1)
                ])
            ],
            MetricBucketingContext.Empty);

        result.Single().Metrics.Should().BeEquivalentTo([
            new DailyMetricIncrement(MetricDimension.Referrer, "Direct", 1),
            new DailyMetricIncrement(MetricDimension.Referrer, "Unknown", 1),
            new DailyMetricIncrement(MetricDimension.Referrer, "google.com", 1),
            new DailyMetricIncrement(MetricDimension.Referrer, "Other", 3)
        ]);
    }
}
