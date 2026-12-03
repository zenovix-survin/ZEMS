
using System.Text;
using System.Text.Json;
using Biometric.ClientAgent.Models;
using Biometric.ClientAgent.Storage;
using Microsoft.Extensions.Logging;

namespace Biometric.ClientAgent.Upload;

public sealed class ActivityUploader
{
    private readonly ClientAgentConfig _config;
    private readonly ActivityQueueStore _queue;
    private readonly HttpClient _http;
    private readonly ILogger<ActivityUploader> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true
    };

    private sealed class ActivityBatchResult
    {
        public int AcceptedCount { get; set; }
        public int DuplicateCount { get; set; }
        public int RejectedCount { get; set; }
        public List<ActivityItemResult> Results { get; set; } = new();
    }

    private sealed class ActivityItemResult
    {
        public Guid ClientEventId { get; set; }
        public string Status { get; set; } = string.Empty;
        public string? ErrorMessage { get; set; }
    }

    public ActivityUploader(
        ClientAgentConfig config,
        ActivityQueueStore sharedQueue,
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

        while (!ct.IsCancellationRequested &&
               await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await FlushAsync(ct);
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "ActivityUploader: flush failed. Pending records remain in local storage.");
            }
        }

        try
        {
            await FlushAsync(CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "ActivityUploader: final flush failed. Records remain stored locally.");
        }

        _logger.LogInformation("ActivityUploader stopped.");
    }

    private async Task FlushAsync(CancellationToken ct)
    {
        var batch = _queue.GetBatch(_config.ActivityUploadBatchSize);

        if (batch.Count == 0)
            return;

        _logger.LogInformation(
            "ActivityUploader: attempting to upload {Count} pending intervals.",
            batch.Count);

        var result = await PostBatchAsync(batch, ct);

        if (result == null)
        {
            _logger.LogWarning(
                "ActivityUploader: no valid per-record acknowledgement received. {Count} records remain pending.",
                batch.Count);

            return;
        }

        var acceptedOrDuplicate = result.Results
            .Where(x => x.Status is "Accepted" or "Duplicate")
            .Select(x => x.ClientEventId)
            .ToList();

        var rejected = result.Results
            .Where(x => x.Status == "Rejected")
            .Select(x => (x.ClientEventId, x.ErrorMessage))
            .ToList();

        // Rejected events are retained in the local rejected table.
        _queue.Reject(rejected);

        // Only acknowledged accepted/duplicate records are deleted.
        _queue.Delete(acceptedOrDuplicate);

        _logger.LogInformation(
            "ActivityUploader: processed batch. Accepted={Accepted}, Duplicates={Duplicates}, Rejected={Rejected}.",
            result.AcceptedCount,
            result.DuplicateCount,
            result.RejectedCount);
    }

    private async Task<ActivityBatchResult?> PostBatchAsync(
        List<CompletedActivityInterval> batch,
        CancellationToken ct)
    {
        try
        {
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

            using var content = new StringContent(
                json,
                Encoding.UTF8,
                "application/json");

            using var response = await _http.PostAsync(
                "api/monitoring/activities",
                content,
                ct);

            if (!response.IsSuccessStatusCode)
            {
                var responseBody =
                    await response.Content.ReadAsStringAsync(ct);

                _logger.LogWarning(
                    "ActivityUploader: API returned {Status}. Response: {Body}",
                    (int)response.StatusCode,
                    responseBody);

                return null;
            }

            var responseJson =
                await response.Content.ReadAsStringAsync(ct);

            var result = JsonSerializer.Deserialize<ActivityBatchResult>(
                responseJson,
                JsonOpts);

            if (result?.Results == null)
                return null;

            // Validate the acknowledgement before changing the local queue.
            var expectedIds = batch
                .Select(x => x.ClientEventId)
                .ToHashSet();

            var returnedIds = result.Results
                .Select(x => x.ClientEventId)
                .ToList();

            if (returnedIds.Count != expectedIds.Count ||
                returnedIds.Distinct().Count() != returnedIds.Count ||
                !expectedIds.SetEquals(returnedIds))
            {
                _logger.LogWarning(
                    "ActivityUploader: API acknowledgement did not match the submitted batch. Keeping all records pending.");

                return null;
            }

            if (result.Results.Any(x =>
                x.Status is not ("Accepted" or "Duplicate" or "Rejected")))
            {
                _logger.LogWarning(
                    "ActivityUploader: API returned an unknown activity status. Keeping all records pending.");

                return null;
            }

            return result;
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "ActivityUploader: upload failed. Batch will remain pending.");

            return null;
        }
    }
}
