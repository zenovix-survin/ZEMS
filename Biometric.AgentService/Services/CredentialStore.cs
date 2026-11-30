using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Biometric.AgentService.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace Biometric.AgentService.Services;

/// <summary>
/// Manages the device access token that the Service and ClientAgent use to
/// authenticate all API calls.
///
/// Token lifecycle:
///  1. On first run: reads the enrollment token from a local secure store
///     (written by the IT installer or a setup wizard).
///  2. Calls POST /api/monitoring/register-device to get a DeviceAccessToken.
///  3. Writes the DeviceAccessToken to Windows Credential Manager (DPAPI-encrypted).
///  4. Writes the shared config file so ClientAgent can read the token on startup.
///  5. On subsequent runs: reads the token from Credential Manager directly.
/// </summary>
public sealed class CredentialStore
{
    // Windows Credential Manager target names.
    private const string EnrollmentTokenTarget = "BiometricAgent/EnrollmentToken";
    private const string DeviceAccessTokenTarget = "BiometricAgent/DeviceAccessToken";
    private const string ApiBaseUrlTarget = "BiometricAgent/ApiBaseUrl";

    private readonly ILogger<CredentialStore> _logger;

    public CredentialStore(ILogger<CredentialStore> logger)
    {
        _logger = logger;
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Enrollment token (written by IT setup; read once during registration)
    // ─────────────────────────────────────────────────────────────────────────

    public string? ReadEnrollmentToken()
        => ReadFromCredentialManager(EnrollmentTokenTarget);

    public void ClearEnrollmentToken()
        => DeleteFromCredentialManager(EnrollmentTokenTarget);

    // ─────────────────────────────────────────────────────────────────────────
    // Device access token (issued by API after registration)
    // ─────────────────────────────────────────────────────────────────────────

    public string? ReadDeviceAccessToken()
        => ReadFromCredentialManager(DeviceAccessTokenTarget);

    public void SaveDeviceAccessToken(string token)
        => WriteToCredentialManager(DeviceAccessTokenTarget, token);

    // ─────────────────────────────────────────────────────────────────────────
    // API base URL
    // ─────────────────────────────────────────────────────────────────────────

    public string? ReadApiBaseUrl()
        => ReadFromCredentialManager(ApiBaseUrlTarget);

    public void SaveApiBaseUrl(string url)
        => WriteToCredentialManager(ApiBaseUrlTarget, url);

    // ─────────────────────────────────────────────────────────────────────────
    // Windows Credential Manager wrappers
    // Using the Win32 CredRead / CredWrite / CredDelete APIs via P/Invoke.
    // The CredentialManagement NuGet package wraps these cleanly.
    // ─────────────────────────────────────────────────────────────────────────

    private string? ReadFromCredentialManager(string target)
    {
        try
        {
            // Use CredentialManagement NuGet package when added.
            // For now, fall back to a local encrypted file as placeholder.
            var filePath = GetSecureFilePath(target);
            if (!File.Exists(filePath)) return null;

            var encrypted = File.ReadAllBytes(filePath);
            var plain = System.Security.Cryptography.ProtectedData.Unprotect(
                encrypted, null,
                System.Security.Cryptography.DataProtectionScope.LocalMachine);
            return Encoding.UTF8.GetString(plain);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "CredentialStore: could not read {Target}", target);
            return null;
        }
    }

    private void WriteToCredentialManager(string target, string value)
    {
        try
        {
            var dir = GetSecureDirectory();
            Directory.CreateDirectory(dir);

            var plain = Encoding.UTF8.GetBytes(value);
            var encrypted = System.Security.Cryptography.ProtectedData.Protect(
                plain, null,
                System.Security.Cryptography.DataProtectionScope.LocalMachine);

            File.WriteAllBytes(GetSecureFilePath(target), encrypted);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "CredentialStore: could not save {Target}", target);
            throw;
        }
    }

    private void DeleteFromCredentialManager(string target)
    {
        try
        {
            var filePath = GetSecureFilePath(target);
            if (File.Exists(filePath)) File.Delete(filePath);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "CredentialStore: could not delete {Target}", target);
        }
    }

    private static string GetSecureDirectory() =>
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
            "BiometricAgent", "secure");

    private static string GetSecureFilePath(string target) =>
        Path.Combine(GetSecureDirectory(), target.Replace("/", "_") + ".bin");
}
