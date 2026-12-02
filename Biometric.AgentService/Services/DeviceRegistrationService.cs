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
            // Recreate the non-secret ClientAgent configuration if necessary.
            WriteSharedConfig();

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
            _credentials.SaveDeviceAccessToken(result.DeviceAccessToken);
            _credentials.SaveApiBaseUrl(_config.ApiBaseUrl);

            // Write only non-secret settings for ClientAgent.
            WriteSharedConfig();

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

    private void WriteSharedConfig()
    {
        var config = new
        {
            pipeName = "ZemsAgentPipe",

            screenshotIntervalSeconds = 300,
            screenshotJpegQuality = 60,

            activityPollIntervalSeconds = 3,
            minIntervalDurationSeconds = 5,
            idleThresholdSeconds = 60,

            activityUploadIntervalSeconds = 60,
            activityUploadBatchSize = 100,

            heartbeatIntervalSeconds = 60,

            showTrayIcon = true,
            showStartupNotification = true
        };

        var directory = Path.GetDirectoryName(_config.SharedConfigPath)
            ?? throw new InvalidOperationException(
                "Shared configuration directory is invalid.");

        Directory.CreateDirectory(directory);

        var json = JsonSerializer.Serialize(config, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        var tempPath = _config.SharedConfigPath + ".tmp";

        File.WriteAllText(tempPath, json);

        File.Move(
            tempPath,
            _config.SharedConfigPath,
            overwrite: true);

        _logger.LogInformation(
            "Non-secret ClientAgent configuration written to {Path}",
            _config.SharedConfigPath);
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
