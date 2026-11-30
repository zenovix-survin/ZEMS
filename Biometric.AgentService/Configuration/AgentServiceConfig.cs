namespace Biometric.AgentService.Configuration;

/// <summary>
/// Strongly-typed configuration for the Windows Service.
/// Bound from the "BiometricAgent" section of appsettings.json.
/// </summary>
public class AgentServiceConfig
{
    public const string SectionName = "BiometricAgent";

    /// <summary>Base URL of the Biometric API.</summary>
    public string ApiBaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Full path to the shared JSON config file read by ClientAgent.
    /// AgentService writes this file after successful device registration.
    /// </summary>
    public string SharedConfigPath { get; set; } =
        @"C:\ProgramData\BiometricAgent\client-config.json";

    /// <summary>How often to check ClientAgent process health (seconds).</summary>
    public int ClientAgentWatchIntervalSeconds { get; set; } = 30;

    /// <summary>Full path to BiometricClientAgent.exe for auto-restart.</summary>
    public string ClientAgentExePath { get; set; } = string.Empty;

    /// <summary>Machine-level heartbeat interval in seconds.</summary>
    public int HeartbeatIntervalSeconds { get; set; } = 60;
}
