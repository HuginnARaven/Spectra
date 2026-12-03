using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Spectra.Application.Interfaces.Utilities;
using Spectra.DataSeeder.Fakers;
using Spectra.Domain.Entities;
using Spectra.Infrastructure.Data;

namespace Spectra.DataSeeder.Seeders;

public class DemoUserSeeder( 
    AppDbContext dbContext, 
    UserManager<User> userManager, 
    IUserAgentParser agentParser, 
    IGeoLocationService geoLocationService,
    IUrlGenerator urlGenerator)
{
    public async Task SeedAsync(
        string username = "demouser", 
        string password = "Demo12345Pass!",
        int urlCount = 5,
        int visitsPerUrl = 50)
    {
        var demoUser = await userManager.FindByNameAsync(username);
        if (demoUser != null)
        {
            await dbContext.Urls.Where(u => u.UserId == demoUser.Id).ExecuteDeleteAsync();
            await userManager.DeleteAsync(demoUser);
        }
        
        var res = await userManager.CreateAsync(new User()
        {
            UserName = username,
            DisplayName = username,
            Email = $"{username}@test.com",
            EmailConfirmed = true,
            CreatedAt = DateTime.UtcNow.AddDays(-180), // for the sake of statistics "realism"
        });

        if (!res.Succeeded) {
            throw new Exception("Could not create user");
        }
        
        var user = await userManager.FindByNameAsync(username) ?? throw new Exception("Could not find user");
        await userManager.AddPasswordAsync(user, password);
        
        var urlsFaker = new UrlFaker(new List<User>() { user }, urlGenerator, user.CreatedAt);
        var urls = urlsFaker.Generate(urlCount);
        dbContext.Urls.AddRange(urls);

        var urlVisitsFaker = new UrlVisitFaker(urls, agentParser, geoLocationService, -30);
        var visits = urlVisitsFaker.Generate(visitsPerUrl * urlCount);
        dbContext.UrlVisits.AddRange(visits);
        
        await dbContext.SaveChangesAsync();
    }
}