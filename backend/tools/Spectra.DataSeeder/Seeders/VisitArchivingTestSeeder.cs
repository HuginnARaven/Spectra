using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Spectra.Domain.Entities;
using Spectra.Domain.Enums;
using Spectra.Infrastructure.Data;

namespace Spectra.DataSeeder.Seeders;

public class VisitArchivingTestSeeder(
    AppDbContext dbContext,
    UserManager<User> userManager)
{
    private const string TestStripeProductId = "prod_test_visit_archiving";
    private const string TestStripePriceId = "price_test_visit_archiving";
    private const string TestStripeSubscriptionId = "sub_test_visit_archiving";
    private const string TestStripeCustomerId = "cus_test_visit_archiving";

    public async Task SeedAsync(
        string username = "archivinguser",
        string password = "Archiving12345Pass!",
        string shortCode = "archtest",
        int retentionDays = 7)
    {
        await CleanupExistingTestDataAsync(username, shortCode);

        var now = DateTime.UtcNow;
        var todayStartUtc = DateTime.SpecifyKind(now.Date, DateTimeKind.Utc);
        var cutOffDate = todayStartUtc.AddDays(-retentionDays);
        
        var user = new User
        {
            UserName = username,
            DisplayName = "Archiving Test User",
            Email = $"{username}@test.com",
            EmailConfirmed = true,
            CreatedAt = todayStartUtc.AddDays(-60),
            LastActive = now
        };

        var createResult = await userManager.CreateAsync(user, password);
        if (!createResult.Succeeded)
        {
            var errors = string.Join(", ", createResult.Errors.Select(e => e.Description));
            throw new InvalidOperationException($"Could not create archiving test user: {errors}");
        }
        
        var plan = new SubscriptionPlan
        {
            Name = "Archiving Test Plan",
            Description = $"Local test plan with {retentionDays}-day raw visit retention",
            IsDefault = false,
            IsActive = false, // Prevents accidental Stripe checkout from UI while keeping subscription active
            HasAccessToGeneralAnalytics = true,
            HasAccessToUrlAnalytics = true,
            HasCustomAliasAccess = true,
            HasEarlyFeatureAccess = false,
            MaxUrlsLimit = 100,
            AnalyticsRetentionDays = retentionDays,
            StripeProductId = TestStripeProductId,
            CreatedAt = todayStartUtc.AddDays(-60)
        };

        var price = new SubscriptionPlanPrice
        {
            PlanId = plan.Id,
            Amount = 999,
            CurrencyCode = "usd",
            Interval = "month",
            IsActive = false,
            StripePriceId = TestStripePriceId,
            CreatedAt = todayStartUtc.AddDays(-60)
        };

        var subscription = new UserSubscription
        {
            UserId = user.Id,
            SubscriptionPlanId = plan.Id,
            SubscriptionPlanPriceId = price.Id,
            Status = SubscriptionStatus.Active,
            CurrentPeriodStart = todayStartUtc.AddDays(-15),
            CurrentPeriodEnd = todayStartUtc.AddDays(15),
            CancelAtPeriodEnd = false,
            StripeSubscriptionId = TestStripeSubscriptionId,
            StripeCustomerId = TestStripeCustomerId,
            CreatedAt = todayStartUtc.AddDays(-15)
        };

        dbContext.SubscriptionPlans.Add(plan);
        dbContext.SubscriptionPlanPrices.Add(price);
        dbContext.UserSubscriptions.Add(subscription);
        
        var url = new Url
        {
            UserId = user.Id,
            OriginalUrl = "https://example.com/visit-archiving-test",
            ShortCode = shortCode,
            CreatedAt = todayStartUtc.AddDays(-30)
        };

        dbContext.Urls.Add(url);

        var visits = BuildDeterministicVisits(url.Id, todayStartUtc, cutOffDate, now);
        dbContext.UrlVisits.AddRange(visits);

        await dbContext.SaveChangesAsync();

        var outdatedCount = visits.Count(v => v.CreatedAt < cutOffDate);
        var retainedCount = visits.Count - outdatedCount;

        Console.WriteLine("=== VisitArchivingTestSeeder completed ===");
        Console.WriteLine($"  User:            {user.Email} / {password} (Id: {user.Id})");
        Console.WriteLine($"  Plan:            {plan.Name} (RetentionDays: {retentionDays}, PlanId: {plan.Id})");
        Console.WriteLine($"  Subscription:    Status={subscription.Status} (Id: {subscription.Id})");
        Console.WriteLine($"  URL:             ShortCode='{url.ShortCode}' (UrlId: {url.Id})");
        Console.WriteLine($"  Cutoff (UTC):    {cutOffDate:yyyy-MM-dd HH:mm:ss}Z");
        Console.WriteLine($"  Seeded Visits:   {visits.Count} total");
        Console.WriteLine($"    - Outdated (< cutoff, should archive):  {outdatedCount} visits across 2 days ({cutOffDate.AddDays(-3):yyyy-MM-dd}: 6, {cutOffDate.AddDays(-1):yyyy-MM-dd}: 8)");
        Console.WriteLine("      * Day 1 verifies single-tail preservation ('Germany': 1 stays 'Germany') & raw device/browser normalization ('iPhone'/'iPad'/'Chrome Mobile')");
        Console.WriteLine("      * Day 2 verifies historical pinned immunity ('United States': 1 stays separate), baseline referrer ('t.co': 1), and long-tail bucketing ('Country=Other': 3, 'Referrer=Other': 4)");
        Console.WriteLine($"    - Retained (>= cutoff, should remain):  {retainedCount} visits (2 on cutoff day, 3 recent)");
    }

    private async Task CleanupExistingTestDataAsync(string username, string shortCode)
    {
        var existingUser = await userManager.FindByNameAsync(username);
        var existingPlanIds = await dbContext.SubscriptionPlans
            .Where(sp => sp.StripeProductId == TestStripeProductId)
            .Select(sp => sp.Id)
            .ToListAsync();
        
        await dbContext.UserSubscriptions
            .Where(us =>
                us.StripeSubscriptionId == TestStripeSubscriptionId ||
                us.StripeCustomerId == TestStripeCustomerId ||
                (existingUser != null && us.UserId == existingUser.Id) ||
                existingPlanIds.Contains(us.SubscriptionPlanId))
            .ExecuteDeleteAsync();

        if (existingPlanIds.Count > 0)
        {
            await dbContext.SubscriptionPlans
                .Where(sp => existingPlanIds.Contains(sp.Id))
                .ExecuteDeleteAsync();
        }
        
        await dbContext.Urls
            .Where(u => u.ShortCode == shortCode || (existingUser != null && u.UserId == existingUser.Id))
            .ExecuteDeleteAsync();

        if (existingUser != null)
        {
            await userManager.DeleteAsync(existingUser);
        }
    }

    private static List<UrlVisit> BuildDeterministicVisits(
        Guid urlId,
        DateTime todayStartUtc,
        DateTime cutOffDate,
        DateTime now)
    {
        var outdatedDay1 = cutOffDate.AddDays(-3);
        var outdatedDay2 = cutOffDate.AddDays(-1);
        var recentDay = cutOffDate.AddDays(Math.Max(1, (int)(todayStartUtc - cutOffDate).TotalDays - 2));
        var recentVisitTime = now > todayStartUtc.AddMinutes(5) ? now.AddMinutes(-5) : now;
        var overlongBrowser = new string('X', 600); // Tests unrecognized browser normalization to "Other" in VisitArchivingWorker

        return
        [
            // Outdated Day 1 (cutoff - 3d): 6 visits -> archived into 1 UrlDailyStatistics (TotalVisits = 6)
            // Establishes "United States" (5 visits) in historical Top-M, keeps single tail item "Germany" (1 visit),
            // and tests raw device/browser normalization ("Samsung SM-S918B"/"Chrome Mobile", "iPhone"/"Mobile Safari", "iPad")
            CreateVisit(urlId, outdatedDay1.AddHours(9), "8.8.8.1", "United States", "New York", "Desktop", "Chrome", "https://www.google.com/search?q=spectra"),
            CreateVisit(urlId, outdatedDay1.AddHours(10), "8.8.8.2", "United States", "New York", "Desktop", "Chrome", "https://google.com/analytics"),
            CreateVisit(urlId, outdatedDay1.AddHours(11), "8.8.8.3", "United States", "Chicago", "Samsung SM-S918B", "Chrome Mobile", "http://WWW.GOOGLE.COM/"),
            CreateVisit(urlId, outdatedDay1.AddHours(14), "8.8.8.4", "United States", "Austin", "iPhone", "Mobile Safari", "https://www.github.com/spectra"),
            CreateVisit(urlId, outdatedDay1.AddHours(15), "8.8.8.5", "United States", "Austin", "iPad", "Mobile Safari", "github.com/issues"),
            CreateVisit(urlId, outdatedDay1.AddHours(18), "85.214.1.10", "Germany", "Berlin", "Desktop", "Firefox", null),

            // Outdated Day 2 (cutoff - 1d, including 5m before cutoff): 8 visits -> archived (TotalVisits = 8)
            // Covers:
            // - null/whitespace normalization ("Unknown" / "Direct"), trimming ("  Ukraine  "), invalid referrer -> "Unknown"
            // - unrecognized/overlong browser -> "Other", "Spider" device -> "Bot"
            // - baseline referrer ("t.co": 1) & historical pinned leader ("United States": 1) staying separate
            // - long-tail 1-visit countries (Peru, Chile, Fiji -> Country "Other": 3) and spam referrers (-> Referrer "Other": 4)
            CreateVisit(urlId, outdatedDay2.AddHours(10), "91.196.1.1", null, null, "   ", "", "Direct"),
            CreateVisit(urlId, outdatedDay2.AddHours(11), "91.196.1.2", "", null, null, "  ", "   "),
            CreateVisit(urlId, outdatedDay2.AddHours(12), "8.8.8.9", "United States", "Boston", "Desktop", "Chrome", "https://spam-one.example/promo"),
            CreateVisit(urlId, outdatedDay2.AddHours(13), "190.12.1.1", "Peru", "Lima", "Desktop", "Firefox", "https://spam-two.example/link"),
            CreateVisit(urlId, outdatedDay2.AddHours(14), "190.13.1.1", "Chile", "Santiago", "iPhone", "Mobile Safari", "https://spam-three.example/ref"),
            CreateVisit(urlId, outdatedDay2.AddHours(15), "91.196.1.3", "  Ukraine  ", "Kyiv", "Mobile", "Chrome", "https://t.co/abc123"),
            CreateVisit(urlId, outdatedDay2.AddHours(16), "202.62.1.1", "Fiji", "Suva", "Desktop", "Edge", "https://random-blog.example/post"),
            CreateVisit(urlId, cutOffDate.AddMinutes(-5), "91.196.1.4", "Ukraine", "Lviv", "Spider", overlongBrowser, "not a valid url"),

            // Exact Cutoff Boundary (>= cutOffDate): 2 visits -> MUST STAY in UrlVisits
            CreateVisit(urlId, cutOffDate, "51.15.1.1", "France", "Paris", "Desktop", "Chrome", "https://news.ycombinator.com/item?id=1"),
            CreateVisit(urlId, cutOffDate.AddHours(12), "51.15.1.2", "France", "Lyon", "Mobile", "Safari", "https://www.reddit.com/r/dotnet"),

            // Recent Visits (within retention window): 3 visits -> MUST STAY in UrlVisits
            CreateVisit(urlId, recentDay.AddHours(9), "81.2.69.145", "United Kingdom", "London", "Desktop", "Edge", "https://www.linkedin.com/feed"),
            CreateVisit(urlId, recentDay.AddHours(18), "81.2.69.146", "United Kingdom", "London", "Desktop", "Edge", "https://linkedin.com/in/test"),
            CreateVisit(urlId, recentVisitTime, "83.10.1.1", "Poland", "Warsaw", "Mobile", "Chrome", null)
        ];
    }

    private static UrlVisit CreateVisit(
        Guid urlId,
        DateTime createdAt,
        string ipAddress,
        string? country,
        string? city,
        string? deviceType,
        string? browser,
        string? referrer)
    {
        return new UrlVisit
        {
            UrlId = urlId,
            CreatedAt = createdAt,
            IpAddress = ipAddress,
            Country = country,
            City = city,
            UserAgent = browser != null ? $"TestAgent/{browser[..Math.Min(browser.Length, 480)]}" : null,
            DeviceType = deviceType,
            Browser = browser,
            Referrer = referrer
        };
    }
}
