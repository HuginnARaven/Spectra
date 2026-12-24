using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Spectra.Application.DTOs.Analytics;
using Spectra.Application.Interfaces;
using Spectra.Application.Interfaces.Utilities;
using Spectra.Domain.Entities;
using Spectra.Domain.Interfaces;
using Spectra.Infrastructure.Services.Utilities;

namespace Spectra.Infrastructure.Services
{
    public class VisitRecordingWorker(IBackgroundAnalyticsQueue queue, ILogger<VisitRecordingWorker> logger, IServiceScopeFactory scopeFactory) : BackgroundService
    {
        private readonly List<VisitLogDto> _batch = new();
        private DateTime _lastFlush = DateTime.UtcNow;

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            logger.LogInformation("VisitRecording Worker started.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    var workItem = await queue.DequeueAsync(stoppingToken);
                    
                    if (workItem != null)
                    {
                        _batch.Add(workItem);
                    }
                    else
                    {
                        await Task.Delay(TimeSpan.FromSeconds(5), stoppingToken);
                    }
                    
                    var timeSinceLastFlush = DateTime.UtcNow - _lastFlush;

                    if (_batch.Count >= 100 || (_batch.Count > 0 && timeSinceLastFlush.TotalSeconds >= 5))
                    {
                        using var scope = scopeFactory.CreateScope();
                        var urlRepository = scope.ServiceProvider.GetRequiredService<IUrlRepository>();
                        var urlVisitRepository = scope.ServiceProvider.GetRequiredService<IUrlVisitRepository>();
                        var uaParser = scope.ServiceProvider.GetRequiredService<IUserAgentParser>();
                        var geoLocationService = scope.ServiceProvider.GetRequiredService<IGeoLocationService>();
                        
                        var shortCodesToUlrIdDict = await urlRepository.GetUrlsIdsByShortCodesAsync(_batch.Select(x => x.ShortCode).ToList(), stoppingToken);
                        var urlVisits = new List<UrlVisit>();

                        foreach (var visitLog in _batch)
                        {
                            if (!shortCodesToUlrIdDict.TryGetValue(visitLog.ShortCode, out var shortCode))
                            {
                                continue;
                            }
                            
                            var clientInfo = uaParser.Parse(visitLog.UserAgent ?? "");
                            var location = geoLocationService.GetLocation(visitLog.IpAddress);
                            
                            urlVisits.Add(new UrlVisit
                            {
                                Id = Guid.NewGuid(),
                                UrlId = shortCode,
                                CreatedAt = DateTime.UtcNow,
                                IpAddress = visitLog.IpAddress,
                                UserAgent = visitLog.UserAgent,
                                Browser = clientInfo.Browser,
                                DeviceType = clientInfo.Device,
                                Country = MetricValueNormalizer.Normalize(location.Country),
                                City = location.City,
                                Referrer = ReferrerNormalizer.Normalize(visitLog.Referer)
                            });
                        }
                        
                        await urlVisitRepository.BatchAddVisitAsync(urlVisits, stoppingToken);
                        
                        _batch.Clear();
                        _lastFlush = DateTime.UtcNow;
                    }
                }
                catch (OperationCanceledException)
                {
                    // Normal stop
                }
                catch (Exception ex)
                {
                    logger.LogError(ex, "Error occurred executing analytics work item.");
                    _batch.Clear();
                    _lastFlush = DateTime.UtcNow;
                }
            }
        }
    }
}