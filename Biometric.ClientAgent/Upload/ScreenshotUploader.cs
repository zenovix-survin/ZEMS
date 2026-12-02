using System.Net.Http.Headers;
using Biometric.ClientAgent.Models;
using Microsoft.Extensions.Logging;

namespace Biometric.ClientAgent.Upload;

/// <summary>
/// Watches the screenshot staging directory for new JPEG files and uploads
/// them to the API as multipart/form-data, then deletes the local file on success.
///
/// Design rules:
///  • Screenshots are staged to disk first by ScreenshotCollector.
///  • Upload happens in the background — network failure does NOT lose screenshots.
///  • Files that fail to upload remain on disk and are retried on the next run.
///  • The staging directory acts as a simple persistent queue.
/// </summary>
public sealed class ScreenshotUploader
{
    private readonly ClientAgentConfig _config;
    private readonly string _stagingDirectory;
    private readonly HttpClient _http;
    private readonly ILogger<ScreenshotUploader> _logger;

    // Timestamps keyed by file path, populated by ScreenshotCollector.
    private readonly System.Collections.Concurrent.ConcurrentDictionary<string, DateTime> _pendingTimestamps = new();

    public ScreenshotUploader(
        ClientAgentConfig config,
        string stagingDirectory,
        HttpClient httpClient,
        ILogger<ScreenshotUploader> logger)
    {
        _config = config;
        _stagingDirectory = stagingDirectory;
        _http = httpClient;
        _logger = logger;
    }

    /// <summary>Called by ScreenshotCollector when a file is ready.</summary>
    public void Enqueue(string filePath, DateTime capturedAtUtc)
        => _pendingTimestamps.TryAdd(filePath, capturedAtUtc);

    public async Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation("ScreenshotUploader started.");

        // Also recover any files left from a previous session that never uploaded.
        await RecoverStagedFilesAsync();

        // Upload loop — wakes up frequently to process new screenshots.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(15));

        while (!ct.IsCancellationRequested && await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await UploadPendingAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "ScreenshotUploader: error");
            }
        }

        _logger.LogInformation("ScreenshotUploader stopped.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Upload
    // ─────────────────────────────────────────────────────────────────────────

    private async Task UploadPendingAsync(CancellationToken ct)
    {
        foreach (var (filePath, capturedAt) in _pendingTimestamps.ToArray())
        {
            if (ct.IsCancellationRequested) break;

            if (!File.Exists(filePath))
            {
                _pendingTimestamps.TryRemove(filePath, out _);
                continue;
            }

            bool success = await UploadFileAsync(filePath, capturedAt, ct);

            if (success)
            {
                _pendingTimestamps.TryRemove(filePath, out _);
                TryDeleteStaged(filePath);
            }
        }
    }

    private async Task<bool> UploadFileAsync(
        string filePath, DateTime capturedAtUtc, CancellationToken ct)
    {
        try
        {
            await using var stream = new FileStream(
                filePath, FileMode.Open, FileAccess.Read, FileShare.Read);

            using var content = new MultipartFormDataContent();

            // capturedAtUtc field
            content.Add(
                new StringContent(capturedAtUtc.ToString("O")),
                "capturedAtUtc");

            // file field
            var fileContent = new StreamContent(stream);
            fileContent.Headers.ContentType =
                new MediaTypeHeaderValue("image/jpeg");
            content.Add(fileContent, "file", Path.GetFileName(filePath));

            //SetAuthHeader();
            var response = await _http.PostAsync(
                "api/monitoring/screenshot", content, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "ScreenshotUploader: API returned {Status} for {File}",
                    (int)response.StatusCode,
                    Path.GetFileName(filePath));
                return false;
            }

            _logger.LogDebug(
                "Screenshot uploaded: {File}", Path.GetFileName(filePath));
            return true;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "ScreenshotUploader: HTTP error uploading {File}",
                Path.GetFileName(filePath));
            return false;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Recovery — pick up staged files from a previous session
    // ─────────────────────────────────────────────────────────────────────────

    private Task RecoverStagedFilesAsync()
    {
        if (!Directory.Exists(_stagingDirectory)) return Task.CompletedTask;

        var files = Directory.GetFiles(_stagingDirectory, "*.jpg");
        foreach (var file in files)
        {
            // Parse the timestamp from the file name: yyyyMMdd_HHmmss_fff.jpg
            if (TryParseTimestampFromFileName(file, out var ts))
                _pendingTimestamps.TryAdd(file, ts);
        }

        if (files.Length > 0)
            _logger.LogInformation(
                "ScreenshotUploader: recovered {Count} staged files from previous session.",
                files.Length);

        return Task.CompletedTask;
    }

    private static bool TryParseTimestampFromFileName(string path, out DateTime ts)
    {
        ts = default;
        var name = Path.GetFileNameWithoutExtension(path); // yyyyMMdd_HHmmss_fff
        return DateTime.TryParseExact(
            name, "yyyyMMdd_HHmmss_fff",
            System.Globalization.CultureInfo.InvariantCulture,
            System.Globalization.DateTimeStyles.AssumeUniversal,
            out ts);
    }

    private void TryDeleteStaged(string path)
    {
        try { File.Delete(path); }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "ScreenshotUploader: could not delete staged file {File}",
                Path.GetFileName(path));
        }
    }

    //private void SetAuthHeader()
    //{
    //    _http.DefaultRequestHeaders.Authorization =
    //        new AuthenticationHeaderValue("Bearer", _config.DeviceAccessToken);
    //}
}
