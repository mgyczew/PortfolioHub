namespace PortfolioHub.Services;

public sealed class PortfolioActivity
{
    private long _lastVisitTicks;

    public void RecordVisit() => Interlocked.Exchange(ref _lastVisitTicks, DateTimeOffset.UtcNow.UtcTicks);

    public bool WasVisitedWithin(TimeSpan window)
    {
        var ticks = Interlocked.Read(ref _lastVisitTicks);
        return ticks != 0 && DateTimeOffset.UtcNow - new DateTimeOffset(ticks, TimeSpan.Zero) <= window;
    }
}

public sealed class WakeBackgroundService(
    PortfolioActivity activity,
    IWakeService wakeService,
    IConfiguration configuration,
    ILogger<WakeBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(configuration.GetValue("Wake:BackgroundIntervalMinutes", 10));
        var activeWindow = TimeSpan.FromMinutes(configuration.GetValue("Wake:ActiveWindowMinutes", 30));

        using var timer = new PeriodicTimer(interval);
        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                if (!activity.WasVisitedWithin(activeWindow))
                    continue;

                var count = wakeService.WakeAll();
                logger.LogInformation("Background wake check started for {ProjectCount} projects", count);
            }
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }
}
