using Microsoft.Extensions.Configuration;
using Spectra.DataSeeder.Seeders;

namespace Spectra.DataSeeder;

public class DatabaseSeeder(
    DemoUserSeeder demoUserSeeder,
    VisitArchivingTestSeeder visitArchivingTestSeeder,
    IConfiguration configuration)
{
    public async Task RunAsync(string? seederOverride = null)
    {
        var targetSeeder = (seederOverride ?? configuration["seeder"] ?? "all").Trim().ToLowerInvariant();

        switch (targetSeeder)
        {
            case "" or "all":
                await demoUserSeeder.SeedAsync();
                await visitArchivingTestSeeder.SeedAsync();
                break;
            case "demo":
                await demoUserSeeder.SeedAsync();
                break;
            case "archiving" or "visit-archiving":
                await visitArchivingTestSeeder.SeedAsync();
                break;
            default:
                throw new ArgumentException(
                    $"Unknown seeder '{targetSeeder}'. Supported values: 'all', 'demo', 'archiving'.");
        }
    }
}