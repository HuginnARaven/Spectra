using Spectra.Domain.Common;

namespace Spectra.Domain.Entities;

public class UrlDailyStatistics : BaseEntity
{
    public DateOnly Date { get; set; }
    public int TotalVisits { get; set; }

    public Guid UrlId { get; set; }
    public Url? Url { get; set; }

    public ICollection<UrlDailyMetric> Metrics { get; set; } = new List<UrlDailyMetric>();
}