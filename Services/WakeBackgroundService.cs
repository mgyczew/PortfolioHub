namespace PortfolioHub.Services;

public sealed class WakeBackgroundService(
    IWakeService wakeService,
    IConfiguration configuration,
    ILogger<WakeBackgroundService> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var interval = TimeSpan.FromMinutes(configuration.GetValue("Wake:BackgroundIntervalMinutes", 10));
        using var timer = new PeriodicTimer(interval);

        try
        {
            StartWakeCheck();
            while (await timer.WaitForNextTickAsync(stoppingToken))
                StartWakeCheck();
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
        }
    }

    private void StartWakeCheck()
    {
        var count = wakeService.WakeAll();
        logger.LogInformation("Background availability check started for {ProjectCount} projects", count);
    }
}
