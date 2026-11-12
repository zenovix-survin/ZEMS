using BiometricSystem.Biometric.Application.Interfaces;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BiometricSystem.Biometric.Worker
{
    public class DailyAttendanceWorker : BackgroundService
    {
        private readonly IServiceScopeFactory _scopeFactory;
        private readonly ILogger<DailyAttendanceWorker> _logger;

        // Check every 15 minutes so employees' shifts are evaluated promptly after they end
        private static readonly TimeSpan Interval = TimeSpan.FromMinutes(15);

        public DailyAttendanceWorker(
            IServiceScopeFactory scopeFactory,
            ILogger<DailyAttendanceWorker> logger)
        {
            _scopeFactory = scopeFactory;
            _logger = logger;
        }


        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            _logger.LogInformation("DailyAttendanceWorker started.");

            while (!stoppingToken.IsCancellationRequested)
            {
                try
                {
                    await ProcessAttendanceAsync();
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Error occurred during background attendance processing.");
                }

                try
                {
                    await Task.Delay(Interval, stoppingToken);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

            }

            _logger.LogInformation("DailyAttendanceWorker stopped.");
        }

        private async Task ProcessAttendanceAsync()
        {
            using var scope = _scopeFactory.CreateScope();
            var processor = scope.ServiceProvider.GetRequiredService<IAttendanceProcessor>();

          

            var istZone = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows()
                    ? "India Standard Time"
                    : "Asia/Kolkata");

            var today = DateOnly.FromDateTime(
                TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, istZone));

            // Credit monthly leaves for the current month
            var leaveService = scope.ServiceProvider.GetRequiredService<ILeaveService>();
            await leaveService.CreditMonthlyLeaveAsync(today.Year, today.Month);

            // 1. Process today (for shifts ending today or earlier today)
            await processor.ProcessAllActiveEmployeesAsync(today);

            // 2. Also process yesterday (to ensure overnight night-shifts ending the next morning are finalized)
            var yesterday = today.AddDays(-1);
            await processor.ProcessAllActiveEmployeesAsync(yesterday);

            // 3. Automatically detect and generate Birthday and Work Anniversary celebration posts for today
            try
            {
                var celebrationService = scope.ServiceProvider.GetRequiredService<ICelebrationService>();
                await celebrationService.GenerateDailyCelebrationPostsAsync(today);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error occurred during daily celebration processing.");
            }
        }
    }
}
