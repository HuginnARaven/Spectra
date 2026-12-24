using Microsoft.EntityFrameworkCore;
using Spectra.Domain.Entities;
using Spectra.Domain.Enums;
using Spectra.Domain.Interfaces;
using Spectra.Infrastructure.Data;

namespace Spectra.Infrastructure.Repositories;

public class UrlVisitRepository(AppDbContext context) : IUrlVisitRepository
{
    public async Task<(IReadOnlyList<UrlVisit> Items, int TotalCount)> GetUrlVisitsAsync(
        int skip,
        int take,
        Guid? urlId = null,
        Guid? userId = null,
        CancellationToken cancellationToken = default)
    {
        var query = context.UrlVisits.AsNoTracking();

        if (urlId.HasValue)
            query = query.Where(v => v.UrlId == urlId.Value);

        if (userId.HasValue)
            query = query.Where(v => v.Url!.UserId == userId.Value);

        query = query.OrderByDescending(v => v.CreatedAt);

        var totalCount = await query.CountAsync(cancellationToken);

        var items = await query
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);

        return (items, totalCount);
    }

    public async Task AddVisitAsync(UrlVisit visit, CancellationToken cancellationToken = default)
    {
        await context.UrlVisits.AddAsync(visit, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task BatchAddVisitAsync(IEnumerable<UrlVisit> batch, CancellationToken cancellationToken = default)
    {
        await context.UrlVisits.AddRangeAsync(batch, cancellationToken);
        await context.SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UrlVisit>> GetExpiredVisitsBatchAsync(
        int defaultRetentionDays,
        DateTime asOfUtc,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        var todayStartUtc = DateTime.SpecifyKind(asOfUtc.Date, DateTimeKind.Utc);

        return await context.UrlVisits
            .AsNoTracking()
            .Join(context.Urls, uv => uv.UrlId, u => u.Id, (uv, u) => new { Visit = uv, u.UserId })
            .LeftJoin(context.UserSubscriptions, x => x.UserId, us => us.UserId, (x, us) => new
            {
                x.Visit,
                RetentionDays = us != null &&
                                (us.Status == SubscriptionStatus.Active ||
                                 (us.CancelAtPeriodEnd && us.CurrentPeriodEnd >= asOfUtc))
                    ? us.SubscriptionPlan.AnalyticsRetentionDays
                    : defaultRetentionDays
            })
            .Where(x => x.RetentionDays >= 0 && x.Visit.CreatedAt < todayStartUtc.AddHours(-x.RetentionDays * 24.0))
            .OrderBy(x => x.Visit.CreatedAt)
            .ThenBy(x => x.Visit.Id)
            .Select(x => x.Visit)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<UrlVisit>> GetVisitsForUrlsOnDateBatchAsync(
        IReadOnlyCollection<Guid> urlIds,
        DateOnly dateUtc,
        int skip,
        int take,
        CancellationToken cancellationToken = default)
    {
        if (urlIds.Count == 0 || take <= 0)
        {
            return [];
        }

        var dayStartUtc = dateUtc.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        var nextDayStartUtc = dayStartUtc.AddDays(1);

        return await context.UrlVisits
            .AsNoTracking()
            .Where(uv => urlIds.Contains(uv.UrlId) &&
                         uv.CreatedAt >= dayStartUtc &&
                         uv.CreatedAt < nextDayStartUtc)
            .OrderBy(uv => uv.CreatedAt)
            .ThenBy(uv => uv.Id)
            .Skip(skip)
            .Take(take)
            .ToListAsync(cancellationToken);
    }

    public async Task DeleteVisitsByIdsAsync(
        IReadOnlyCollection<Guid> visitIds,
        CancellationToken cancellationToken = default)
    {
        if (visitIds.Count == 0)
        {
            return;
        }

        await context.UrlVisits
            .Where(uv => visitIds.Contains(uv.Id))
            .ExecuteDeleteAsync(cancellationToken);
    }
}
