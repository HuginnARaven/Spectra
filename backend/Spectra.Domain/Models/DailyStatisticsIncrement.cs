using Spectra.Domain.Enums;

namespace Spectra.Domain.Models;

public sealed record DailyMetricIncrement(
    MetricDimension Dimension,
    string Value,
    int Count);

public sealed record DailyStatisticsIncrement(
    Guid UrlId,
    DateOnly Date,
    int TotalVisits,
    IReadOnlyCollection<DailyMetricIncrement> Metrics);
