namespace BiometricSystem.Biometric.Api.Services;

public sealed class LiveScreenSessionCleanupService : BackgroundService
{
    private readonly LiveScreenSessionRegistry _sessions;
    private readonly ILogger<LiveScreenSessionCleanupService> _logger;

    public LiveScreenSessionCleanupService(
        LiveScreenSessionRegistry sessions,
        ILogger<LiveScreenSessionCleanupService> logger)
    {
        _sessions = sessions;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(5));

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                _sessions.RemoveExpiredSessions();
            }
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            _logger.LogInformation(
                "Live screen cleanup service stopped.");
        }
    }
}//Without this background worker, abandoned viewing requests could remain in memory and occupy available session slots.