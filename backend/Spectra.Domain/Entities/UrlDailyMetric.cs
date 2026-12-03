using Spectra.Domain.Common;
using Spectra.Domain.Enums;

namespace Spectra.Domain.Entities;

public class UrlDailyMetric : BaseEntity
{
    public MetricDimension Dimension { get; set; }
    public string Value { get; set; } = string.Empty;
    public int VisitsCount { get; set; }

    public Guid UrlDailyStatisticsId { get; set; }
    public UrlDailyStatistics? DailyStatistics { get; set; }
}