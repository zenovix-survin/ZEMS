using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Biometric.AgentService.Configuration;
using Biometric.AgentService.Services;
using Microsoft.Extensions.Logging;

namespace Biometric.AgentService.Services;

/// <summary>
/// Handles device registration on first run.
///
/// Flow:
///  1. Check Credential Manager for an existing DeviceAccessToken. If found → skip.
///  2. Read the enrollment token from Credential Manager (written by IT setup).
///  3. Collect machine info (MAC address, machine name, OS).
///  4. POST /api/monitoring/register-device.
///  5. Save the returned DeviceAccessToken to Credential Manager.
///  6. Write the shared config file for ClientAgent.
///  7. Clear the one-time enrollment token so it cannot be replayed.
/// </summary>
public sealed class DeviceRegistrationService
{
    private readonly AgentServiceConfig _config;
    private readonly CredentialStore _credentials;
    private readonly HttpClient _http;
    private readonly ILogger<DeviceRegistrationService> _logger;

    private const string AgentVersion = "1.0.0";

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase
    };

    public DeviceRegistrationService(
        AgentServiceConfig config,
        CredentialStore credentials,
        HttpClient httpClient,
        ILogger<DeviceRegistrationService> logger)
    {
        _config = config;
        _credentials = credentials;
        _http = httpClient;
        _logger = logger;
    }

    /// <summary>
    /// Returns true if the device is already registered (token exists).
    /// Returns false if registration failed or enrollment token is missing.
    /// </summary>
    public async Task<bool> EnsureRegisteredAsync(CancellationToken ct)
    {
        // Already registered?
        var existingToken = _credentials.ReadDeviceAccessToken();
        if (!string.IsNullOrWhiteSpace(existingToken))
        {
            await WriteSharedConfigAsync(existingToken);

            _logger.LogInformation(
                "DeviceRegistration: device already registered.");

            return true;
        }
        // Read one-time enrollment token placed by IT setup.
        var enrollmentToken = _credentials.ReadEnrollmentToken();
        if (string.IsNullOrWhiteSpace(enrollmentToken))
        {
            _logger.LogWarning(
                "DeviceRegistration: no enrollment token found. " +
                "Run the enrollment wizard or IT setup to configure this device.");
            return false;
        }

        _logger.LogInformation("DeviceRegistration: registering device with API...");

        var macAddress = GetMacAddress();
        var payload = new
        {
            enrollmentToken,
            machineName = Environment.MachineName,
            macAddress,
            operatingSystem = Environment.OSVersion.ToString(),
            agentVersion = AgentVersion
        };

        try
        {
            var json = JsonSerializer.Serialize(payload, JsonOpts);
            using var content = new StringContent(json, Encoding.UTF8, "application/json");
            var response = await _http.PostAsync("api/monitoring/register-device", content, ct);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogError(
                    "DeviceRegistration: API returned {Status}. " +
                    "Check enrollment token and employee assignment.",
                    (int)response.StatusCode);
                return false;
            }

            var body = await response.Content.ReadAsStringAsync(ct);
            var result = JsonSerializer.Deserialize<RegistrationResponse>(body, JsonOpts);

            if (result == null || string.IsNullOrWhiteSpace(result.DeviceAccessToken))
            {
                _logger.LogError("DeviceRegistration: invalid response from API.");
                return false;
            }

            // Keep the device token exclusively in AgentService.
            _credentials.SaveDeviceAccessToken(result.DeviceAccessToken, result.TokenExpiresAtUtc);
            _credentials.SaveApiBaseUrl(_config.ApiBaseUrl);

            // Write only non-secret settings for ClientAgent.
            await WriteSharedConfigAsync(result.DeviceAccessToken);

            // Clear the one-time enrollment token after successful registration.
            _credentials.ClearEnrollmentToken();

            _logger.LogInformation(
                "DeviceRegistration: registered successfully. Employee: {Employee}",
                result.WindowsUserName);

            return true;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "DeviceRegistration: registration failed");
            return false;
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Shared config (read by ClientAgent)
    // ─────────────────────────────────────────────────────────────────────────

    private async Task WriteSharedConfigAsync(string deviceToken)
    {
        using var request = new HttpRequestMessage(
            HttpMethod.Get,
            "api/monitoring/device-config");

        request.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", deviceToken);

        using var response = await _http.SendAsync(request);

        if (!response.IsSuccessStatusCode)
        {
            _logger.LogWarning(
                "Could not fetch monitoring configuration. API returned {Status}. Existing configuration will be preserved.",
                (int)response.StatusCode);

            return;
        }

        var json = await response.Content.ReadAsStringAsync();

        var settings = JsonSerializer.Deserialize<MonitoringConfigResponse>(
            json,
            new JsonSerializerOptions
            {
                PropertyNameCaseInsensitive = true
            });

        if (settings == null)
        {
            _logger.LogWarning("Monitoring configuration response was invalid.");
            return;
        }

        // Validate values before writing the shared configuration.
        if (settings.ScreenshotIntervalSeconds < 0 ||
            settings.ScreenshotJpegQuality is < 1 or > 100 ||
            settings.ActivityPollIntervalSeconds < 1 ||
            settings.MinIntervalDurationSeconds < 1 ||
            settings.IdleThresholdSeconds < 1 ||
            settings.ActivityUploadIntervalSeconds < 1 ||
            settings.ActivityUploadBatchSize is < 1 or > 500)
        {
            _logger.LogWarning(
                "Monitoring configuration contains invalid values. Existing configuration will be preserved.");
            return;
        }

        var config = new
        {
            pipeName = "ZemsAgentPipe",
            screenshotIntervalSeconds = settings.ScreenshotIntervalSeconds,
            screenshotJpegQuality = settings.ScreenshotJpegQuality,
            activityPollIntervalSeconds = settings.ActivityPollIntervalSeconds,
            minIntervalDurationSeconds = settings.MinIntervalDurationSeconds,
            idleThresholdSeconds = settings.IdleThresholdSeconds,
            activityUploadIntervalSeconds = settings.ActivityUploadIntervalSeconds,
            activityUploadBatchSize = settings.ActivityUploadBatchSize,
            heartbeatIntervalSeconds = 60,
            showTrayIcon = settings.ShowTrayIcon,
            showStartupNotification = settings.ShowStartupNotification
        };

        var directory = Path.GetDirectoryName(_config.SharedConfigPath)
            ?? throw new InvalidOperationException(
                "Shared configuration directory is invalid.");

        Directory.CreateDirectory(directory);

        var output = JsonSerializer.Serialize(config, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        var tempPath = _config.SharedConfigPath + ".tmp";

        await File.WriteAllTextAsync(tempPath, output);

        File.Move(
            tempPath,
            _config.SharedConfigPath,
            overwrite: true);

        _logger.LogInformation(
            "Administrator monitoring configuration saved to {Path}.",
            _config.SharedConfigPath);
    }

    private sealed class MonitoringConfigResponse
    {
        public int ScreenshotIntervalSeconds { get; set; } = 300;
        public int ScreenshotJpegQuality { get; set; } = 60;
        public int ActivityPollIntervalSeconds { get; set; } = 3;
        public int MinIntervalDurationSeconds { get; set; } = 5;
        public int IdleThresholdSeconds { get; set; } = 60;
        public int ActivityUploadIntervalSeconds { get; set; } = 60;
        public int ActivityUploadBatchSize { get; set; } = 100;
        public bool ShowTrayIcon { get; set; } = true;
        public bool ShowStartupNotification { get; set; } = true;
    }   

    // ─────────────────────────────────────────────────────────────────────────
    // Machine info
    // ─────────────────────────────────────────────────────────────────────────

    private static string GetMacAddress()
    {
        try
        {
            return System.Net.NetworkInformation.NetworkInterface
                .GetAllNetworkInterfaces()
                .Where(nic =>
                    nic.OperationalStatus == System.Net.NetworkInformation.OperationalStatus.Up &&
                    nic.NetworkInterfaceType != System.Net.NetworkInformation.NetworkInterfaceType.Loopback)
                .Select(nic => nic.GetPhysicalAddress().ToString())
                .FirstOrDefault(mac => !string.IsNullOrWhiteSpace(mac) && mac != "000000000000")
                ?? "UNKNOWN";
        }
        catch
        {
            return "UNKNOWN";
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Wire DTOs
    // ─────────────────────────────────────────────────────────────────────────

    private sealed class RegistrationResponse
    {
        public int ComputerDeviceId { get; set; }
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = string.Empty;
        public string WindowsUserName { get; set; } = string.Empty;
        public string DeviceAccessToken { get; set; } = string.Empty;
        public DateTime TokenExpiresAtUtc { get; set; }
    }
}
