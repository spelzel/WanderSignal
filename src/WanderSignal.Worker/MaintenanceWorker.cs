using WanderSignal.Data;

namespace WanderSignal.Worker;

/// <summary>
/// Runs the retention purge once a day at Maintenance:RetentionPurgeLocalHour (local time),
/// and once at startup. Kill switch: Maintenance:RetentionPurgeEnabled = false.
/// Makes no external calls and costs nothing.
/// </summary>
/// <remarks>
/// BackgroundService = the .NET equivalent of a Windows Service's main loop. ExecuteAsync runs
/// until the host stops; stoppingToken is signalled on shutdown so the loop can exit cleanly.
/// </remarks>
public sealed class MaintenanceWorker(
    RetentionPurge purge, IConfiguration config, TimeProvider time, ILogger<MaintenanceWorker> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await RunPurgeAsync(stoppingToken);

        while (!stoppingToken.IsCancellationRequested)
        {
            var delay = UntilNextRun();
            logger.LogInformation("Next retention purge in {Hours:0.0} hours.", delay.TotalHours);
            try { await Task.Delay(delay, time, stoppingToken); }
            catch (OperationCanceledException) { break; }

            await RunPurgeAsync(stoppingToken);
        }
    }

    private async Task RunPurgeAsync(CancellationToken ct)
    {
        if (!config.GetValue("Maintenance:RetentionPurgeEnabled", true))
        {
            logger.LogInformation("Retention purge is disabled (Maintenance:RetentionPurgeEnabled = false).");
            return;
        }
        try
        {
            await purge.RunAsync(time.GetUtcNow().UtcDateTime, ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            // Log and keep the worker alive; tomorrow's run will try again.
            logger.LogError(ex, "Retention purge failed.");
        }
    }

    private TimeSpan UntilNextRun()
    {
        int hour = Math.Clamp(config.GetValue("Maintenance:RetentionPurgeLocalHour", 3), 0, 23);
        var now = time.GetLocalNow();
        var next = new DateTimeOffset(now.Year, now.Month, now.Day, hour, 0, 0, now.Offset);
        if (next <= now) next = next.AddDays(1);
        return next - now;
    }
}
