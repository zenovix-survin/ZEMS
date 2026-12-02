using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Biometric.ClientAgent.Models;
using Microsoft.Extensions.Logging;

namespace Biometric.ClientAgent.Upload;

/// <summary>
/// Drains the completed-activity queue and POSTs batches to the API.
///
/// Design rules:
///  • Runs on its own timer, independent of the ActivityCollector poll timer.
///  • Respects configurable batch size (default 100 events per request).
///  • ClientEventId makes every batch idempotent — safe to retry on failure.
///  • Failed batches are re-queued so no data is lost on transient errors.
///  • Bearer token is attached from config (issued by AgentService on registration).
/// </summary>
public sealed class ActivityUploader
{
    private readonly ClientAgentConfig _config;
    private readonly ConcurrentQueue<CompletedActivityInterval> _queue;
    private readonly HttpClient _http;
    private readonly ILogger<ActivityUploader> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public ActivityUploader(
        ClientAgentConfig config,
        ConcurrentQueue<CompletedActivityInterval> sharedQueue,
        HttpClient httpClient,
        ILogger<ActivityUploader> logger)
    {
        _config = config;
        _queue = sharedQueue;
        _http = httpClient;
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation(
            "ActivityUploader started. FlushInterval={Interval}s BatchSize={Size}",
            _config.ActivityUploadIntervalSeconds,
            _config.ActivityUploadBatchSize);

        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(_config.ActivityUploadIntervalSeconds));

        while (!ct.IsCancellationRequested && await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await FlushAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "ActivityUploader: unexpected error during flush");
            }
        }

        // Final flush on shutdown.
        await FlushAsync(CancellationToken.None);
        _logger.LogInformation("ActivityUploader stopped.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Flush
    // ─────────────────────────────────────────────────────────────────────────

    private async Task FlushAsync(CancellationToken ct)
    {
        if (_queue.IsEmpty) return;

        // Drain up to BatchSize items.
        var batch = new List<CompletedActivityInterval>(_config.ActivityUploadBatchSize);
        while (batch.Count < _config.ActivityUploadBatchSize && _queue.TryDequeue(out var item))
            batch.Add(item);

        if (batch.Count == 0) return;

        _logger.LogDebug("ActivityUploader: uploading {Count} intervals", batch.Count);

        bool success = await PostBatchAsync(batch, ct);

        if (!success)
        {
            // Re-queue all items so they are retried next flush.
            _logger.LogWarning(
                "ActivityUploader: batch upload failed — re-queuing {Count} intervals",
                batch.Count);
            foreach (var item in batch)
                _queue.Enqueue(item);
        }
        else
        {
            _logger.LogInformation(
                "ActivityUploader: uploaded {Count} intervals", batch.Count);
        }
    }

    private async Task<bool> PostBatchAsync(
        List<CompletedActivityInterval> batch,
        CancellationToken ct)
    {
        try
        {
            // Map to the wire DTO that matches EmployeeActivityBatchDto on the server.
            var payload = new
            {
                activities = batch.Select(i => new
                {
                    clientEventId = i.ClientEventId,
                    activityType = i.ActivityType,
                    applicationName = i.ApplicationName,
                    windowTitle = i.WindowTitle,
                    websiteUrl = i.WebsiteUrl,
                    startedAtUtc = i.StartedAtUtc,
                    endedAtUtc = (DateTime?)i.EndedAtUtc
                }).ToList()
            };

            var json = JsonSerializer.Serialize(payload, JsonOpts);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");

            //SetAuthHeader();
            var response = await _http.PostAsync(
                "api/monitoring/activities", content, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "ActivityUploader: API returned {Status}",
                    (int)response.StatusCode);
                return false;
            }

            return true;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "ActivityUploader: HTTP request failed");
            return false;
        }
    }

    //private void SetAuthHeader()
    //{
    //    _http.DefaultRequestHeaders.Authorization =
    //        new AuthenticationHeaderValue("Bearer", _config.DeviceAccessToken);
    //}
}
