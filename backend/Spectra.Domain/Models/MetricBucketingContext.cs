using Spectra.Domain.Enums;

namespace Spectra.Domain.Models;

public sealed record HistoricalMetricCount(
    Guid ScopeId,
    MetricDimension Dimension,
    string Value,
    int TotalVisits);

public sealed record ExistingOtherMetricKey(
    Guid UrlId,
    DateOnly Date,
    MetricDimension Dimension);

public sealed record MetricBucketingContext(
    IReadOnlyDictionary<Guid, Guid> UrlOwners,
    IReadOnlyCollection<HistoricalMetricCount> UserHistoricalTotals,
    IReadOnlyCollection<HistoricalMetricCount> UrlHistoricalTotals,
    IReadOnlyCollection<ExistingOtherMetricKey> ExistingOtherMetrics)
{
    public static MetricBucketingContext Empty { get; } = new(
        new Dictionary<Guid, Guid>(),
        [],
        [],
        []);
}
