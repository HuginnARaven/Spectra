using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Spectra.Application.Interfaces;
using Spectra.Application.Interfaces.Utilities;
using Spectra.Application.Services;
using Spectra.Domain.Entities;
using Spectra.Domain.Interfaces;
using Spectra.Infrastructure.Data;
using Spectra.Infrastructure.Repositories;
using Spectra.Infrastructure.Services;
using Spectra.Infrastructure.Services.Utilities;
using StackExchange.Redis;
using System.Text;
using Microsoft.Extensions.Options;
using Spectra.Application.Common.Settings;
using Spectra.Application.DTOs;
using Spectra.Infrastructure.Queries;
using Stripe;
using IdentityService = Spectra.Infrastructure.Services.IdentityService;

namespace Spectra.Infrastructure
{
    public static class DependencyInjection
    {
        public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
        {
            var connectionString = configuration.GetConnectionString("DefaultConnection");

            services.AddDbContext<AppDbContext>(options => options.UseNpgsql(connectionString));
            services.AddScoped<IUrlRepository, UrlRepository>();
            services.AddScoped<IUrlVisitRepository, UrlVisitRepository>();
            services.AddScoped<IUrlDailyStatisticsRepository, UrlDailyStatisticsRepository>();
            services.AddScoped<ISubscriptionPlanRepository, SubscriptionPlanRepository>();

            var redisConnectionString = configuration.GetConnectionString("Redis");
            services.AddSingleton<IConnectionMultiplexer>(sp => ConnectionMultiplexer.Connect(redisConnectionString));
            services.AddScoped<IUrlCacheService, RedisUrlCacheService>();
            
            services.AddIdentityCore<User>(options =>
            {
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredLength = 6;
                options.User.RequireUniqueEmail = true;
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<AppDbContext>()
            .AddDefaultTokenProviders();

            var jwtSettings = configuration.GetSection("JwtSettings");
            var secretKey = jwtSettings["Secret"];

            services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).
                AddJwtBearer(options =>
                {
                    options.TokenValidationParameters = new TokenValidationParameters
                    {
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = jwtSettings["Issuer"],
                        ValidAudience = jwtSettings["Audience"],
                        IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(secretKey!))
                    };
                });

            services.AddHttpClient();

            services.AddSingleton<IJwtTokenGenerator, JwtTokenGeneratorService>();
            services.AddScoped<IIdentityService, IdentityService>();

            services.AddSingleton<IUserAgentParser, UserAgentParser>();

            services.AddSingleton<IGeoLocationService, GeoLocationService>();

            services.AddSingleton<IBackgroundAnalyticsQueue, RedisAnalyticsQueue>();
            services.AddHostedService<VisitRecordingWorker>();
            services.AddHostedService<VisitArchivingWorker>();

            // Services (Application Services)
            services.AddSingleton<IUrlGenerator, RandomUrlGenerator>();

            services.AddScoped<IUrlAnalyticsQueries, UrlAnalyticsQueries>();
            
            services.AddScoped<IExternalAuthService, ExternalAuthService>();
            services.AddScoped<IEmailService, EmailService>();
            
            services.AddScoped<IPaymentService, StripeService>();
            services.AddScoped<IUserSubscriptionRepository, UserSubscriptionRepository>();
            services.AddScoped<IPaymentSynchronizationService, RedisPaymentSynchronizationService>();
            
            services.Configure<GoogleAuthSettings>(configuration.GetSection("GoogleAuth"));
            services.Configure<EmailSettings>(configuration.GetSection("EmailSettings"));
            services.Configure<StripeSettings>(configuration.GetSection("StripeSettings"));
            
            services.AddSingleton(provider =>
            {
                var options = provider.GetRequiredService<IOptions<StripeSettings>>();
                return new StripeClient(options.Value.SecretKey); 
            });
            
            return services;
        }
    }
}