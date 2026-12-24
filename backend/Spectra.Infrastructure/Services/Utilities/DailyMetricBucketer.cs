using Spectra.Domain.Enums;
using Spectra.Domain.Models;

namespace Spectra.Infrastructure.Services.Utilities;

public static class DailyMetricBucketer
{
    public const string OtherValue = MetricValueNormalizer.OtherValue;
    public const int UserHistoricalTopLimit = 15;
    public const int UrlHistoricalTopLimit = 10;
    public const int DailyEmergingTopLimit = 10;
    public const int MinEmergingVisitsCount = 2;

    private static readonly HashSet<string> BaselineReferrers = new(StringComparer.OrdinalIgnoreCase)
    {
        "google.com",
        "bing.com",
        "duckduckgo.com",
        "t.co",
        "x.com",
        "facebook.com",
        "linkedin.com",
        "instagram.com",
        "youtube.com",
        "github.com",
        "reddit.com",
        "t.me",
        "tiktok.com"
    };

    public static IReadOnlyList<DailyStatisticsIncrement> ApplyBucketing(
        IReadOnlyCollection<DailyStatisticsIncrement> rawIncrements,
        MetricBucketingContext context)
    {
        if (rawIncrements.Count == 0)
        {
            return [];
        }

        var userTotals = BuildHistoricalLookup(context.UserHistoricalTotals);
        var urlTotals = BuildHistoricalLookup(context.UrlHistoricalTotals);
        var existingOthers = context.ExistingOtherMetrics
            .Select(k => (k.UrlId, k.Date, k.Dimension))
            .ToHashSet();

        var mergedIncrements = rawIncrements
            .GroupBy(i => (i.UrlId, i.Date))
            .Select(g => new DailyStatisticsIncrement(
                g.Key.UrlId,
                g.Key.Date,
                g.Sum(x => x.TotalVisits),
                g.SelectMany(x => x.Metrics)
                    .Where(m => m.Count > 0)
                    .GroupBy(m => (m.Dimension, m.Value))
                    .Select(mg => new DailyMetricIncrement(mg.Key.Dimension, mg.Key.Value, mg.Sum(x => x.Count)))
                    .ToList()))
            .OrderBy(i => i.Date)
            .ThenBy(i => i.UrlId)
            .ToList();

        var result = new List<DailyStatisticsIncrement>(mergedIncrements.Count);

        foreach (var increment in mergedIncrements)
        {
            context.UrlOwners.TryGetValue(increment.UrlId, out var ownerUserId);
            var hasOwner = ownerUserId != Guid.Empty;

            var bucketedMetrics = new List<DailyMetricIncrement>(increment.Metrics.Count);

            foreach (var dimensionGroup in increment.Metrics.GroupBy(m => m.Dimension))
            {
                var dimension = dimensionGroup.Key;

                if (dimension is MetricDimension.Device or MetricDimension.Browser)
                {
                    bucketedMetrics.AddRange(dimensionGroup);
                    continue;
                }

                var pinnedValues = BuildPinnedSet(
                    increment.UrlId,
                    ownerUserId,
                    hasOwner,
                    dimension,
                    userTotals,
                    urlTotals);

                var dimensionResult = BucketHighCardinalityDimension(
                    increment.UrlId,
                    increment.Date,
                    dimension,
                    dimensionGroup,
                    pinnedValues,
                    existingOthers);

                bucketedMetrics.AddRange(dimensionResult);

                UpdateHistoricalLookup(
                    increment.UrlId,
                    ownerUserId,
                    hasOwner,
                    dimension,
                    dimensionResult,
                    userTotals,
                    urlTotals);
            }

            result.Add(new DailyStatisticsIncrement(
                increment.UrlId,
                increment.Date,
                increment.TotalVisits,
                bucketedMetrics));
        }

        return result;
    }

    private static List<DailyMetricIncrement> BucketHighCardinalityDimension(
        Guid urlId,
        DateOnly date,
        MetricDimension dimension,
        IEnumerable<DailyMetricIncrement> rawMetrics,
        HashSet<string> pinnedValues,
        HashSet<(Guid UrlId, DateOnly Date, MetricDimension Dimension)> existingOthers)
    {
        var output = new List<DailyMetricIncrement>();
        var unpinnedCandidates = new List<DailyMetricIncrement>();
        var incomingOtherCount = 0;

        var orderedMetrics = rawMetrics
            .OrderByDescending(m => m.Count)
            .ThenBy(m => m.Value, StringComparer.Ordinal);

        foreach (var metric in orderedMetrics)
        {
            if (string.Equals(metric.Value, OtherValue, StringComparison.OrdinalIgnoreCase))
            {
                incomingOtherCount += metric.Count;
                continue;
            }

            if (IsReservedValue(dimension, metric.Value))
            {
                output.Add(metric);
                continue;
            }

            if (IsPinnedValue(dimension, metric.Value, pinnedValues))
            {
                output.Add(metric);
                continue;
            }

            unpinnedCandidates.Add(metric);
        }

        var tailItems = new List<DailyMetricIncrement>();
        var emergingKept = 0;

        foreach (var candidate in unpinnedCandidates)
        {
            if (emergingKept < DailyEmergingTopLimit && candidate.Count >= MinEmergingVisitsCount)
            {
                output.Add(candidate);
                emergingKept++;
            }
            else
            {
                tailItems.Add(candidate);
            }
        }

        var otherKey = (urlId, date, dimension);
        var hasExistingOther = incomingOtherCount > 0 || existingOthers.Contains(otherKey);

        if (tailItems.Count == 0)
        {
            if (incomingOtherCount > 0)
            {
                output.Add(new DailyMetricIncrement(dimension, OtherValue, incomingOtherCount));
                existingOthers.Add(otherKey);
            }
        }
        else if (tailItems.Count == 1 && !hasExistingOther)
        {
            // Collapsing a single item into "Other" saves 0 DB rows while losing real metric fidelity.
            output.Add(tailItems[0]);
        }
        else
        {
            var totalOtherCount = incomingOtherCount + tailItems.Sum(m => m.Count);
            output.Add(new DailyMetricIncrement(dimension, OtherValue, totalOtherCount));
            existingOthers.Add(otherKey);
        }

        return output;
    }

    private static bool IsReservedValue(MetricDimension dimension, string value)
    {
        if (string.Equals(value, MetricValueNormalizer.UnknownValue, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        return dimension == MetricDimension.Referrer &&
               string.Equals(value, ReferrerNormalizer.DirectValue, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsPinnedValue(
        MetricDimension dimension,
        string value,
        HashSet<string> historicalPinnedValues)
    {
        if (historicalPinnedValues.Contains(value))
        {
            return true;
        }

        return dimension == MetricDimension.Referrer && BaselineReferrers.Contains(value);
    }

    private static HashSet<string> BuildPinnedSet(
        Guid urlId,
        Guid ownerUserId,
        bool hasOwner,
        MetricDimension dimension,
        Dictionary<(Guid ScopeId, MetricDimension Dimension), Dictionary<string, int>> userTotals,
        Dictionary<(Guid ScopeId, MetricDimension Dimension), Dictionary<string, int>> urlTotals)
    {
        var pinned = new HashSet<string>(StringComparer.Ordinal);

        if (hasOwner && userTotals.TryGetValue((ownerUserId, dimension), out var userDimensionTotals))
        {
            foreach (var entry in userDimensionTotals
                         .OrderByDescending(kv => kv.Value)
                         .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                         .Take(UserHistoricalTopLimit))
            {
                pinned.Add(entry.Key);
            }
        }

        if (urlTotals.TryGetValue((urlId, dimension), out var urlDimensionTotals))
        {
            foreach (var entry in urlDimensionTotals
                         .OrderByDescending(kv => kv.Value)
                         .ThenBy(kv => kv.Key, StringComparer.Ordinal)
                         .Take(UrlHistoricalTopLimit))
            {
                pinned.Add(entry.Key);
            }
        }

        return pinned;
    }

    private static void UpdateHistoricalLookup(
        Guid urlId,
        Guid ownerUserId,
        bool hasOwner,
        MetricDimension dimension,
        IReadOnlyCollection<DailyMetricIncrement> storedMetrics,
        Dictionary<(Guid ScopeId, MetricDimension Dimension), Dictionary<string, int>> userTotals,
        Dictionary<(Guid ScopeId, MetricDimension Dimension), Dictionary<string, int>> urlTotals)
    {
        foreach (var metric in storedMetrics)
        {
            if (string.Equals(metric.Value, OtherValue, StringComparison.OrdinalIgnoreCase) ||
                IsReservedValue(dimension, metric.Value))
            {
                continue;
            }

            AddToScopeLookup(urlTotals, (urlId, dimension), metric.Value, metric.Count);

            if (hasOwner)
            {
                AddToScopeLookup(userTotals, (ownerUserId, dimension), metric.Value, metric.Count);
            }
        }
    }

    private static Dictionary<(Guid ScopeId, MetricDimension Dimension), Dictionary<string, int>> BuildHistoricalLookup(
        IReadOnlyCollection<HistoricalMetricCount> items)
    {
        var lookup = new Dictionary<(Guid ScopeId, MetricDimension Dimension), Dictionary<string, int>>();

        foreach (var item in items)
        {
            if (item.TotalVisits <= 0 ||
                string.Equals(item.Value, OtherValue, StringComparison.OrdinalIgnoreCase) ||
                IsReservedValue(item.Dimension, item.Value))
            {
                continue;
            }

            AddToScopeLookup(lookup, (item.ScopeId, item.Dimension), item.Value, item.TotalVisits);
        }

        return lookup;
    }

    private static void AddToScopeLookup(
        Dictionary<(Guid ScopeId, MetricDimension Dimension), Dictionary<string, int>> lookup,
        (Guid ScopeId, MetricDimension Dimension) key,
        string value,
        int count)
    {
        if (!lookup.TryGetValue(key, out var map))
        {
            map = new Dictionary<string, int>(StringComparer.Ordinal);
            lookup[key] = map;
        }

        map[value] = map.TryGetValue(value, out var existing) ? existing + count : count;
    }
}
