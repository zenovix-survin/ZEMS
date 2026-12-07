
using BiometricSystem.Biometric.Application.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace BiometricSystem.Biometric.Application.Services;

/// <summary>
/// Automatically deletes monitoring records and their associated
/// screenshot files after three calendar months.
///
/// Attendance, leave, employee, device and assignment records
/// are deliberately not deleted.
/// </summary>
public sealed class MonitoringDataRetentionService : BackgroundService
{
    private const int BatchSize = 250;

    private static readonly TimeSpan CleanupInterval =
        TimeSpan.FromHours(24);

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<MonitoringDataRetentionService> _logger;

    public MonitoringDataRetentionService(
        IServiceScopeFactory scopeFactory,
        IWebHostEnvironment environment,
        ILogger<MonitoringDataRetentionService> logger)
    {
        _scopeFactory = scopeFactory;
        _environment = environment;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(
        CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Monitoring data retention service started. Retention=3 months.");

        // Run once when the API starts.
        await RunCleanupSafelyAsync(stoppingToken);

        using var timer = new PeriodicTimer(CleanupInterval);

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                if (!await timer.WaitForNextTickAsync(stoppingToken))
                    break;

                await RunCleanupSafelyAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
        }

        _logger.LogInformation(
            "Monitoring data retention service stopped.");
    }

    private async Task RunCleanupSafelyAsync(CancellationToken ct)
    {
        try
        {
            var cutoffUtc = DateTime.UtcNow.AddMonths(-3);

            using var scope = _scopeFactory.CreateScope();

            var db = scope.ServiceProvider
                .GetRequiredService<AppDbContext>();

            _logger.LogInformation(
                "Starting monitoring cleanup. Cutoff={CutoffUtc}",
                cutoffUtc);

            var deletedScreenshots =
                await DeleteOldScreenshotsAsync(db, cutoffUtc, ct);

            var deletedActivities =
                await DeleteOldActivitiesAsync(db, cutoffUtc, ct);

            _logger.LogInformation(
                "Monitoring cleanup completed. Screenshots={Screenshots}, Activities={Activities}",
                deletedScreenshots,
                deletedActivities);
        }
        catch (OperationCanceledException)
            when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Monitoring data cleanup failed. It will retry at the next scheduled run.");
        }
    }

    private async Task<int> DeleteOldScreenshotsAsync(
        AppDbContext db,
        DateTime cutoffUtc,
        CancellationToken ct)
    {
        var storageRoot = Path.GetFullPath(
            Path.Combine(
                _environment.ContentRootPath,
                "App_Data",
                "EmployeeScreenshots"));

        var deletedCount = 0;

        while (!ct.IsCancellationRequested)
        {
            var batch = await db.EmployeeScreenshots
                .Where(s => s.CapturedAtUtc < cutoffUtc)
                .OrderBy(s => s.CapturedAtUtc)
                .Take(BatchSize)
                .ToListAsync(ct);

            if (batch.Count == 0)
                break;

            var removedRecords = new List<
                BiometricSystem.Biometric.Domain.Entities.EmployeeScreenshot>();

            foreach (var screenshot in batch)
            {
                try
                {
                    var fullPath = GetSafeScreenshotPath(
                        storageRoot,
                        screenshot.StorageKey);

                    // Invalid paths are retained for investigation.
                    if (fullPath == null)
                    {
                        _logger.LogError(
                            "Skipping screenshot {Id}: invalid storage path.",
                            screenshot.Id);

                        continue;
                    }

                    // A missing physical file is also safe to clean
                    // from the database.
                    if (File.Exists(fullPath))
                        File.Delete(fullPath);

                    removedRecords.Add(screenshot);
                }
                catch (Exception ex)
                {
                    _logger.LogWarning(
                        ex,
                        "Could not delete screenshot file for record {Id}. Record will be retained for retry.",
                        screenshot.Id);
                }
            }

            if (removedRecords.Count == 0)
                break;

            db.EmployeeScreenshots.RemoveRange(removedRecords);

            // If this fails after file deletion, the next cleanup
            // will find the missing file and retry the DB deletion.
            await db.SaveChangesAsync(ct);

            deletedCount += removedRecords.Count;
        }

        return deletedCount;
    }

    private async Task<int> DeleteOldActivitiesAsync(
        AppDbContext db,
        DateTime cutoffUtc,
        CancellationToken ct)
    {
        var deletedCount = 0;

        while (!ct.IsCancellationRequested)
        {
            var ids = await db.EmployeeActivityLogs
                .AsNoTracking()
                .Where(a => a.StartedAtUtc < cutoffUtc)
                .OrderBy(a => a.StartedAtUtc)
                .Select(a => a.Id)
                .Take(BatchSize)
                .ToListAsync(ct);

            if (ids.Count == 0)
                break;

            var deleted = await db.EmployeeActivityLogs
                .Where(a => ids.Contains(a.Id))
                .ExecuteDeleteAsync(ct);

            deletedCount += deleted;
        }

        return deletedCount;
    }

    private static string? GetSafeScreenshotPath(
        string storageRoot,
        string storageKey)
    {
        if (string.IsNullOrWhiteSpace(storageKey))
            return null;

        var normalizedKey = storageKey.Replace(
            '/',
            Path.DirectorySeparatorChar);

        var fullPath = Path.GetFullPath(
            Path.Combine(storageRoot, normalizedKey));

        var relativePath = Path.GetRelativePath(
            storageRoot,
            fullPath);

        if (relativePath == ".." ||
            relativePath.StartsWith(
                ".." + Path.DirectorySeparatorChar,
                StringComparison.Ordinal) ||
            Path.IsPathRooted(relativePath))
        {
            return null;
        }

        return fullPath;
    }
}
