using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Biometric.ClientAgent.Models;
using Microsoft.Extensions.Logging;

namespace Biometric.ClientAgent.Services;

/// <summary>
/// Sends periodic heartbeat pings to the API so the server knows this
/// ClientAgent session is running inside the employee's interactive session.
///
/// This is separate from the Windows Service heartbeat (machine-level).
/// This heartbeat is session-level: it carries the Windows username and
/// agent version so the admin dashboard can show "online / offline" status
/// per employee desktop session.
/// </summary>
public sealed class HeartbeatService
{
    private readonly ClientAgentConfig _config;
    private readonly HttpClient _http;
    private readonly ILogger<HeartbeatService> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    private const string AgentVersion = "1.0.0";

    public HeartbeatService(
        ClientAgentConfig config,
        HttpClient httpClient,
        ILogger<HeartbeatService> logger)
    {
        _config = config;
        _http = httpClient;
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation(
            "HeartbeatService started. Interval={Interval}s",
            _config.HeartbeatIntervalSeconds);

        // Also send a client-status report on startup.
        await ReportClientStatusAsync(ct);

        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(_config.HeartbeatIntervalSeconds));

        while (!ct.IsCancellationRequested &&
               await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await ReportClientStatusAsync(ct);
            }
            catch (OperationCanceledException)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "HeartbeatService: client status report failed.");
            }
        }

        _logger.LogInformation("HeartbeatService stopped.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Heartbeat (machine-level ping — the same endpoint as AgentService uses)
    // ─────────────────────────────────────────────────────────────────────────

    private async Task SendHeartbeatAsync(CancellationToken ct)
    {
        var payload = new
        {
            agentVersion = AgentVersion,
            windowsUserName = Environment.UserName,
            reportedAtUtc = DateTime.UtcNow
        };

        await PostJsonAsync("api/monitoring/heartbeat", payload, ct);
        _logger.LogDebug("Heartbeat sent.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Client status (interactive session presence)
    // ─────────────────────────────────────────────────────────────────────────

    private async Task ReportClientStatusAsync(CancellationToken ct)
    {
        var payload = new
        {
            isClientAgentRunning = true,
            clientAgentVersion = AgentVersion,
            windowsUserName = Environment.UserName,
            lastClientHeartbeatUtc = DateTime.UtcNow
        };

        bool ok = await PostJsonAsync("api/monitoring/client-status", payload, ct);
        if (ok)
            _logger.LogInformation("Client status reported to API.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Helpers
    // ─────────────────────────────────────────────────────────────────────────

    private async Task<bool> PostJsonAsync(string relativeUrl, object payload, CancellationToken ct)
    {
        try
        {
            //SetAuthHeader();
            var json = JsonSerializer.Serialize(payload, JsonOpts);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _http.PostAsync(relativeUrl, content, ct);
            return response.IsSuccessStatusCode;
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(ex, "HeartbeatService: request to {Url} failed", relativeUrl);
            return false;
        }
    }

    //private void SetAuthHeader()
    //{
    //    _http.DefaultRequestHeaders.Authorization =
    //        new AuthenticationHeaderValue("Bearer", _config.DeviceAccessToken);
    //}
}
