using System.Collections.Concurrent;
using Biometric.ClientAgent.Collectors;
using Biometric.ClientAgent.Models;
using Biometric.ClientAgent.Services;
using Biometric.ClientAgent.Upload;
using Microsoft.Extensions.Logging;

namespace Biometric.ClientAgent.Services;

/// <summary>
/// Orchestrates all monitoring loops inside the employee's interactive desktop session.
/// 
/// Owns the shared queue of <see cref="CompletedActivityInterval"/> records that
/// flows from <see cref="ActivityCollector"/> → <see cref="ActivityUploader"/>.
///
/// All loops run concurrently via Task.WhenAll so that a slow upload
/// never blocks screenshot capture or activity polling.
/// </summary>
public sealed class MonitoringOrchestrator : IDisposable
{
    private readonly ClientAgentConfig _config;
    private readonly ILogger<MonitoringOrchestrator> _logger;
    private readonly ILoggerFactory _loggerFactory;
    private readonly HttpClient _http;
    private readonly string _stagingDirectory;

    private bool _disposed;

    public MonitoringOrchestrator(
        ClientAgentConfig config,
        HttpClient httpClient,
        string stagingDirectory,
        ILoggerFactory loggerFactory)
    {
        _config = config;
        _http = httpClient;
        _stagingDirectory = stagingDirectory;
        _loggerFactory = loggerFactory;
        _logger = loggerFactory.CreateLogger<MonitoringOrchestrator>();
    }

    public async Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation("MonitoringOrchestrator starting all loops...");

        // Shared queue between ActivityCollector and ActivityUploader.
        var activityQueue = new ConcurrentQueue<CompletedActivityInterval>();

        // Instantiate collectors and uploaders.
        var activityCollector = new ActivityCollector(
            _config, activityQueue,
            _loggerFactory.CreateLogger<ActivityCollector>());

        var screenshotCollector = new ScreenshotCollector(
            _config, _stagingDirectory,
            _loggerFactory.CreateLogger<ScreenshotCollector>());

        var activityUploader = new ActivityUploader(
            _config, activityQueue, _http,
            _loggerFactory.CreateLogger<ActivityUploader>());

        var screenshotUploader = new ScreenshotUploader(
            _config, _stagingDirectory, _http,
            _loggerFactory.CreateLogger<ScreenshotUploader>());

        var heartbeatService = new HeartbeatService(
            _config, _http,
            _loggerFactory.CreateLogger<HeartbeatService>());

        // Wire screenshot capture → uploader.
        screenshotCollector.ScreenshotReady += screenshotUploader.Enqueue;

        // Run all loops concurrently. Any unhandled exception in a loop
        // is surfaced here without killing the other loops.
        await Task.WhenAll(
            RunSafe(activityCollector.RunAsync(ct), nameof(ActivityCollector)),
            RunSafe(screenshotCollector.RunAsync(ct), nameof(ScreenshotCollector)),
            RunSafe(activityUploader.RunAsync(ct), nameof(ActivityUploader)),
            RunSafe(screenshotUploader.RunAsync(ct), nameof(ScreenshotUploader)),
            RunSafe(heartbeatService.RunAsync(ct), nameof(HeartbeatService))
        );

        _logger.LogInformation("MonitoringOrchestrator: all loops stopped.");
    }

    private async Task RunSafe(Task task, string name)
    {
        try
        {
            await task;
        }
        catch (OperationCanceledException)
        {
            // Normal shutdown — ignore.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "MonitoringOrchestrator: unhandled error in {Loop}", name);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
    }
}
