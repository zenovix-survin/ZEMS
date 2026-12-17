using Biometric.AgentService.Configuration;
using Biometric.AgentService.Services;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace Biometric.AgentService;

/// <summary>
/// The main Windows Service worker.
///
/// Responsibilities (Service layer only — NO desktop interaction):
///  1. Device registration on first run.
///  2. Machine-level heartbeat.
///  3. ClientAgent process health watch.
///  4. Config health monitoring.
///
/// NOT responsible for:
///  - Screenshot capture (ClientAgent)
///  - Foreground window detection (ClientAgent)
///  - Activity upload (ClientAgent)
/// </summary>
public sealed class Worker : BackgroundService
{
    private readonly AgentServiceConfig _config;
    private readonly CredentialStore _credentials;
    private readonly DeviceRegistrationService _registration;
    private readonly ClientAgentWatcher _watcher;
    private readonly HttpClient _http;
    private readonly ILogger<Worker> _logger;

    private static readonly JsonSerializerOptions JsonOpts = new()
    { PropertyNamingPolicy = JsonNamingPolicy.CamelCase };

    private const string ServiceVersion = "1.0.0";

    public Worker(
        IOptions<AgentServiceConfig> config,
        CredentialStore credentials,
        DeviceRegistrationService registration,
        ClientAgentWatcher watcher,
        HttpClient http,
        ILogger<Worker> logger)
    {
        _config = config.Value;
        _credentials = credentials;
        _registration = registration;
        _watcher = watcher;
        _http = http;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Biometric AgentService starting...");

        // ── Step 1: Device registration ───────────────────────────────────
        bool registered = false;
        int registrationAttempts = 0;

        while (!registered && !stoppingToken.IsCancellationRequested)
        {
            registered = await _registration.EnsureRegisteredAsync(stoppingToken);

            if (!registered)
            {
                registrationAttempts++;
                // Retry registration every 5 minutes if it failed.
                _logger.LogWarning(
                    "AgentService: registration not complete (attempt {N}). " +
                    "Retrying in 5 minutes...", registrationAttempts);

                await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
            }
        }

        if (stoppingToken.IsCancellationRequested) return;

        _logger.LogInformation("AgentService: device is registered. Starting service loops.");

        // ── Step 2: Run service loops in parallel ─────────────────────────
        await Task.WhenAll(
            RunHeartbeatLoopAsync(stoppingToken), 
            RunTokenRenewalLoopAsync(stoppingToken),
            _watcher.RunAsync(stoppingToken)
        );

        _logger.LogInformation("Biometric AgentService stopped.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Machine-level heartbeat
    // ─────────────────────────────────────────────────────────────────────────

    private async Task RunHeartbeatLoopAsync(
       CancellationToken ct)
    {
        var interval = TimeSpan.FromSeconds(
            _config.HeartbeatIntervalSeconds);

        _logger.LogInformation(
            "Heartbeat loop started. Interval={Interval}s",
            interval.TotalSeconds);

        while (!ct.IsCancellationRequested)
        {
            try
            {
                await SendHeartbeatAsync(ct);
            }
            catch (OperationCanceledException)
                when (ct.IsCancellationRequested)
            {
                // Actual service shutdown.
                break;
            }
            catch (OperationCanceledException ex)
            {
                // Temporary HTTP timeout.
                // Keep the heartbeat loop running.
                _logger.LogWarning(
                    ex,
                    "Heartbeat request timed out. Will retry.");
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Heartbeat failed. Will retry.");
            }

            try
            {
                await Task.Delay(interval, ct);
            }
            catch (OperationCanceledException)
                when (ct.IsCancellationRequested)
            {
                break;
            }
        }

        _logger.LogInformation(
            "Heartbeat loop stopped.");
    }

    private async Task SendHeartbeatAsync(
       CancellationToken ct)
    {
        var token = _credentials.ReadDeviceAccessToken();

        if (string.IsNullOrWhiteSpace(token))
        {
            _logger.LogWarning(
                "Heartbeat skipped: device token unavailable.");

            return;
        }

        var payload = new
        {
            agentVersion = ServiceVersion,
            windowsUserName = Environment.UserName,
            reportedAtUtc = DateTime.UtcNow
        };

        var json = JsonSerializer.Serialize(
            payload,
            JsonOpts);

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "api/monitoring/heartbeat");

        request.Headers.Authorization =
            new AuthenticationHeaderValue(
                "Bearer",
                token);

        request.Content = new StringContent(
            json,
            Encoding.UTF8,
            "application/json");

        using var response = await _http.SendAsync(
            request,
            ct);

        if (response.IsSuccessStatusCode)
        {
            _logger.LogInformation(
                "Machine heartbeat sent successfully.");
        }
        else
        {
            _logger.LogWarning(
                "Machine heartbeat returned HTTP {StatusCode}",
                (int)response.StatusCode);
        }
    }

    private async Task RunTokenRenewalLoopAsync(CancellationToken ct)
    {
        _logger.LogInformation("Device token renewal loop started.");

        while (!ct.IsCancellationRequested)
        {
            try
            {
                var expiry = _credentials.ReadDeviceAccessTokenExpiresAtUtc();

                // If expiry is missing, attempt renewal immediately.
                // This also handles existing installations upgraded
                // from the previous version.
                var renewalTime = expiry?.AddDays(-7) ?? DateTime.UtcNow;

                var delay = renewalTime - DateTime.UtcNow;

                if (delay > TimeSpan.Zero)
                {
                    _logger.LogInformation(
                        "Device token renewal scheduled at {RenewalTimeUtc}.",
                        renewalTime);

                    await Task.Delay(delay, ct);
                }

                var renewed = await TryRenewDeviceTokenAsync(ct);

                if (!renewed)
                {
                    _logger.LogWarning(
                        "Device token renewal failed. Retrying in 1 hour.");

                    await Task.Delay(TimeSpan.FromHours(1), ct);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Device token renewal loop failed.");

                await Task.Delay(TimeSpan.FromHours(1), ct);
            }
        }
    }

    private async Task<bool> TryRenewDeviceTokenAsync(CancellationToken ct)
    {
        var currentToken = _credentials.ReadDeviceAccessToken();

        if (string.IsNullOrWhiteSpace(currentToken))
        {
            _logger.LogError(
                "Cannot renew device token because no token is stored.");

            return false;
        }

        using var request = new HttpRequestMessage(
            HttpMethod.Post,
            "api/monitoring/refresh-device-token");

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", currentToken);

        using var response = await _http.SendAsync(request, ct);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Device token renewal API returned HTTP {StatusCode}.",
                (int)response.StatusCode);

            if (response.StatusCode == System.Net.HttpStatusCode.Unauthorized)
            {
                _logger.LogError(
                    "Device token renewal was rejected. " +
                    "If the recovery period has passed, administrator re-enrollment is required.");
            }

            return false;
        }

        var responseBody = await response.Content.ReadAsStringAsync(ct);

        var result = JsonSerializer.Deserialize<TokenRefreshResponse>(
            responseBody,
            JsonOpts);

        if (result == null ||
            string.IsNullOrWhiteSpace(result.DeviceAccessToken) ||
            result.TokenExpiresAtUtc <= DateTime.UtcNow)
        {
            _logger.LogError(
                "Device token renewal returned an invalid response.");

            return false;
        }

        // Save the replacement token and its expiry.
        _credentials.SaveDeviceAccessToken(
            result.DeviceAccessToken,
            result.TokenExpiresAtUtc);

        _logger.LogInformation(
            "Device access token renewed successfully. New expiry: {ExpiryUtc}",
            result.TokenExpiresAtUtc);

        return true;
    }

    private sealed class TokenRefreshResponse
    {
        public string DeviceAccessToken { get; set; } = string.Empty;

        public DateTime TokenExpiresAtUtc { get; set; }
    }
}
