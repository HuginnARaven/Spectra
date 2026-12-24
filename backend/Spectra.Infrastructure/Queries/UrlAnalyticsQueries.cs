using Microsoft.EntityFrameworkCore;
using Spectra.Application.DTOs.Analytics;
using Spectra.Application.Interfaces;
using Spectra.Domain.Enums;
using Spectra.Infrastructure.Data;

namespace Spectra.Infrastructure.Queries;

public class UrlAnalyticsQueries(AppDbContext context): IUrlAnalyticsQueries
{
    public async Task<UrlAnalyticsDto> GetUrlAnalyticsByIdAsync(string id, string userId, CancellationToken cancellationToken = default)
    {
        var urlId = Guid.Parse(id);
        var parsedUserId = Guid.Parse(userId);

        bool hasAccess = await context.Urls.AnyAsync(u => u.Id == urlId && u.UserId == parsedUserId, cancellationToken);
        if (!hasAccess)
        {
            throw new ArgumentException("User does not own this url");
        }

        var thirtyDaysAgo = DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(-30), DateTimeKind.Utc);
        var thirtyDaysAgoDate = DateOnly.FromDateTime(thirtyDaysAgo);
        
        var baseQuery = context.UrlVisits
            .Where(v => v.UrlId == urlId)
            .AsNoTracking()
            .AsQueryable();

        var archivedStatsQuery = context.UrlDailyStatistics
            .Where(s => s.UrlId == urlId)
            .AsNoTracking()
            .AsQueryable();

        var archivedMetricsQuery = context.UrlDailyMetrics
            .Where(m => m.DailyStatistics!.UrlId == urlId)
            .AsNoTracking()
            .AsQueryable();
        
        var totalVisits = await baseQuery.CountAsync(cancellationToken)
                        + await archivedStatsQuery.SumAsync(s => s.TotalVisits, cancellationToken);
        
        var topCountries = await baseQuery
            .Select(v => new
            {
                Country = string.IsNullOrEmpty(v.Country) ? "Unknown" : v.Country,
                Visits = 1
            })
            .Concat(archivedMetricsQuery
                .Where(m => m.Dimension == MetricDimension.Country)
                .Select(m => new
                {
                    Country = m.Value,
                    Visits = m.VisitsCount
                }))
            .GroupBy(v => v.Country)
            .Select(g => new CountryVisit { Country = g.Key, Visits = g.Sum(x => x.Visits) })
            .OrderByDescending(x => x.Visits)
            .ToListAsync(cancellationToken);
        
        var deviceDistribution = await baseQuery
            .Select(x => new
            {
                Device = string.IsNullOrEmpty(x.DeviceType) ? "Unknown" : x.DeviceType,
                Visits = 1
            })
            .Concat(archivedMetricsQuery
                .Where(m => m.Dimension == MetricDimension.Device)
                .Select(m => new
                {
                    Device = m.Value,
                    Visits = m.VisitsCount
                }))
            .GroupBy(x => x.Device)
            .Select(g => new DeviceVisit { Device = g.Key, Visits = g.Sum(x => x.Visits) })
            .ToListAsync(cancellationToken);
        
        var last30DaysRaw = await baseQuery
            .Where(v => v.CreatedAt >= thirtyDaysAgo)
            .Select(v => new
            {
                Date = DateOnly.FromDateTime(v.CreatedAt),
                Visits = 1
            })
            .Concat(archivedStatsQuery
                .Where(s => s.Date >= thirtyDaysAgoDate)
                .Select(s => new
                {
                    Date = s.Date,
                    Visits = s.TotalVisits
                }))
            .GroupBy(v => v.Date)
            .Select(g => new { Date = g.Key, Visits = g.Sum(x => x.Visits) })
            .OrderBy(v => v.Date)
            .ToListAsync(cancellationToken);

        var last30DaysTask = last30DaysRaw
            .Select(x => new DailyVisit
            {
                Date = x.Date.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                Visits = x.Visits
            })
            .ToList();
        
        return new UrlAnalyticsDto
        {
            TotalVisits = totalVisits,
            TopCountries = topCountries,
            DeviceDistribution = deviceDistribution,
            Last30DaysVisits = last30DaysTask
        };
    }

    public async Task<TrendAnalyticsDto> GetTrendAnalyticsAsync(string userId, CancellationToken cancellationToken = default)
    {
        var parsedUserId = Guid.Parse(userId);
        var todayStartUtc = DateTime.SpecifyKind(DateTime.UtcNow.Date, DateTimeKind.Utc);
        var thirtyDaysAgo = todayStartUtc.AddDays(-30);
        var sixtyDaysAgo = todayStartUtc.AddDays(-60);
        var thirtyDaysAgoDate = DateOnly.FromDateTime(thirtyDaysAgo);
        var sixtyDaysAgoDate = DateOnly.FromDateTime(sixtyDaysAgo);
        
        var baseQuery = context.UrlVisits
            .Where(v => v.Url!.UserId == parsedUserId && v.CreatedAt >= sixtyDaysAgo)
            .AsNoTracking()
            .AsQueryable();

        var archivedStatsQuery = context.UrlDailyStatistics
            .Where(s => s.Url!.UserId == parsedUserId && s.Date >= sixtyDaysAgoDate)
            .AsNoTracking()
            .AsQueryable();

        var archivedMetricsQuery = context.UrlDailyMetrics
            .Where(m => m.DailyStatistics!.Url!.UserId == parsedUserId && m.DailyStatistics.Date >= sixtyDaysAgoDate)
            .AsNoTracking()
            .AsQueryable();

        var visitsStats = await baseQuery
            .Select(v => new
            {
                CurrentVisits = v.CreatedAt >= thirtyDaysAgo ? 1 : 0,
                PreviousVisits = v.CreatedAt < thirtyDaysAgo ? 1 : 0
            })
            .Concat(archivedStatsQuery
                .Select(s => new
                {
                    CurrentVisits = s.Date >= thirtyDaysAgoDate ? s.TotalVisits : 0,
                    PreviousVisits = s.Date < thirtyDaysAgoDate ? s.TotalVisits : 0
                }))
            .GroupBy(v => 1)
            .Select(gv => new
            {
                CurrentVisits = gv.Sum(v => v.CurrentVisits),
                PreviousVisits = gv.Sum(v => v.PreviousVisits)
            })
            .FirstOrDefaultAsync(cancellationToken);
        
        var referrerStats = await baseQuery
            .Select(v => new
            {
                Name = string.IsNullOrEmpty(v.Referrer) ? "Direct" : v.Referrer,
                CurrentVisits = v.CreatedAt >= thirtyDaysAgo ? 1 : 0,
                PreviousVisits = v.CreatedAt < thirtyDaysAgo ? 1 : 0
            })
            .Concat(archivedMetricsQuery
                .Where(m => m.Dimension == MetricDimension.Referrer)
                .Select(m => new
                {
                    Name = m.Value,
                    CurrentVisits = m.DailyStatistics!.Date >= thirtyDaysAgoDate ? m.VisitsCount : 0,
                    PreviousVisits = m.DailyStatistics!.Date < thirtyDaysAgoDate ? m.VisitsCount : 0
                }))
            .GroupBy(v => v.Name)
            .Select(gv => new
            {
                Name = gv.Key,
                CurrentVisits = gv.Sum(v => v.CurrentVisits),
                PreviousVisits = gv.Sum(v => v.PreviousVisits)
            })
            .OrderBy(x => x.Name == "Other" ? 2 : x.Name == "Unknown" ? 1 : 0)
            .ThenByDescending(x => x.CurrentVisits)
            .Take(5)
            .ToListAsync(cancellationToken);

        var deviceStats = await baseQuery
            .Select(v => new
            {
                Name = string.IsNullOrEmpty(v.DeviceType) ? "Unknown" : v.DeviceType,
                CurrentVisits = v.CreatedAt >= thirtyDaysAgo ? 1 : 0,
                PreviousVisits = v.CreatedAt < thirtyDaysAgo ? 1 : 0
            })
            .Concat(archivedMetricsQuery
                .Where(m => m.Dimension == MetricDimension.Device)
                .Select(m => new
                {
                    Name = m.Value,
                    CurrentVisits = m.DailyStatistics!.Date >= thirtyDaysAgoDate ? m.VisitsCount : 0,
                    PreviousVisits = m.DailyStatistics!.Date < thirtyDaysAgoDate ? m.VisitsCount : 0
                }))
            .GroupBy(v => v.Name)
            .Select(gv => new
            {
                Name = gv.Key,
                CurrentVisits = gv.Sum(v => v.CurrentVisits),
                PreviousVisits = gv.Sum(v => v.PreviousVisits)
            })
            .OrderBy(x => x.Name == "Unknown" ? 2 : x.Name == "Other" ? 1 : 0)
            .ThenByDescending(x => x.CurrentVisits)
            .Take(5)
            .ToListAsync(cancellationToken);
        
        var countriesStats = await baseQuery
            .Select(v => new
            {
                Name = string.IsNullOrEmpty(v.Country) ? "Unknown" : v.Country,
                CurrentVisits = v.CreatedAt >= thirtyDaysAgo ? 1 : 0,
                PreviousVisits = v.CreatedAt < thirtyDaysAgo ? 1 : 0
            })
            .Concat(archivedMetricsQuery
                .Where(m => m.Dimension == MetricDimension.Country)
                .Select(m => new
                {
                    Name = m.Value,
                    CurrentVisits = m.DailyStatistics!.Date >= thirtyDaysAgoDate ? m.VisitsCount : 0,
                    PreviousVisits = m.DailyStatistics!.Date < thirtyDaysAgoDate ? m.VisitsCount : 0
                }))
            .GroupBy(v => v.Name)
            .Select(gv => new
            {
                Name = gv.Key,
                CurrentVisits = gv.Sum(v => v.CurrentVisits),
                PreviousVisits = gv.Sum(v => v.PreviousVisits)
            })
            .OrderBy(x => x.Name == "Other" ? 2 : x.Name == "Unknown" ? 1 : 0)
            .ThenByDescending(x => x.CurrentVisits)
            .Take(5)
            .ToListAsync(cancellationToken);
        
        var visitsResult = visitsStats ?? new { CurrentVisits = 0, PreviousVisits = 0 };
        
        return new TrendAnalyticsDto
        {
            Visits = new VisitsTrendAnalyticsDto()
            {
                Value = visitsResult.CurrentVisits,
                TrendPercentage = CalculateTrendPercentage(visitsResult.CurrentVisits, visitsResult.PreviousVisits)
            },
            Devices = deviceStats.Select(stat => new DeviceTrendAnalyticsDto()
            {
                Name = stat.Name,
                Value = stat.CurrentVisits,
                TrendPercentage = CalculateTrendPercentage(stat.CurrentVisits, stat.PreviousVisits)
            }).ToList(),
            Countries = countriesStats.Select(stat => new CountryTrendAnalyticsDto()
            {
                Name = stat.Name,
                Value = stat.CurrentVisits,
                TrendPercentage = CalculateTrendPercentage(stat.CurrentVisits, stat.PreviousVisits)
            }).ToList(),
            Referrers = referrerStats.Select(stat => new ReferrerTrendAnalyticsDto()
            {
                Name = stat.Name,
                Value = stat.CurrentVisits,
                TrendPercentage = CalculateTrendPercentage(stat.CurrentVisits, stat.PreviousVisits)
            }).ToList()
        };
    }

    public async Task<IReadOnlyCollection<DevicesVisitsByDayDto>> GetDevicesVisitsByDaysAsync(string userId, CancellationToken cancellationToken = default)
    {
        var parsedUserId = Guid.Parse(userId);
        var thirtyDaysAgo = DateTime.SpecifyKind(DateTime.UtcNow.Date.AddDays(-30), DateTimeKind.Utc);
        var thirtyDaysAgoDate = DateOnly.FromDateTime(thirtyDaysAgo);
        
        var rawData = await context.UrlVisits.AsNoTracking()
            .Where(v => v.Url!.UserId == parsedUserId && v.CreatedAt >= thirtyDaysAgo)
            .Select(v => new
            {
                DeviceType = string.IsNullOrEmpty(v.DeviceType) ? "Unknown" : v.DeviceType,
                Date = DateOnly.FromDateTime(v.CreatedAt),
                Visits = 1
            })
            .Concat(context.UrlDailyMetrics.AsNoTracking()
                .Where(m => m.DailyStatistics!.Url!.UserId == parsedUserId &&
                            m.DailyStatistics.Date >= thirtyDaysAgoDate &&
                            m.Dimension == MetricDimension.Device)
                .Select(m => new
                {
                    DeviceType = m.Value,
                    Date = m.DailyStatistics!.Date,
                    Visits = m.VisitsCount
                }))
            .GroupBy(v => new
            {
                DeviceType = v.DeviceType,
                Date = v.Date
            })
            .Select(gv => new
            {
                DeviceType = gv.Key.DeviceType,
                Date = gv.Key.Date,
                Visits = gv.Sum(v => v.Visits)
            })
            .OrderBy(d => d.Date)
            .ToListAsync(cancellationToken);

        return rawData
            .GroupBy(d => d.Date)
            .Select(gd => new DevicesVisitsByDayDto() 
            { 
                Date = gd.Key.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc),
                DeviceVisits = gd.Select(d => new DeviceVisitsByDay() 
                { 
                    Device = d.DeviceType, 
                    Visits = d.Visits 
                }).ToList() 
            })
            .ToList();
    }

    private double CalculateTrendPercentage(int current30DaysVisits, int previous30DaysVisits)
    {
        return previous30DaysVisits == 0 ? (current30DaysVisits > 0 ? 100 : 0) : Math.Round((double)(current30DaysVisits - previous30DaysVisits) / previous30DaysVisits * 100, 2);
    }
}
