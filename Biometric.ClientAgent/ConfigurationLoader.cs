using System.Text.Json;
using Biometric.ClientAgent.Models;

namespace Biometric.ClientAgent;

/// <summary>
/// Loads ClientAgentConfig from a JSON file written by the AgentService after
/// device registration. The file is stored in ProgramData so both the Windows
/// Service (AgentService) and the interactive app (ClientAgent) can access it.
///
/// Path: C:\ProgramData\BiometricAgent\client-config.json
/// </summary>
internal static class ConfigurationLoader
{
    private static readonly string ConfigPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "BiometricAgent",
        "client-config.json");

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true
    };

    public static ClientAgentConfig Load()
    {
        if (!File.Exists(ConfigPath))
            return new ClientAgentConfig(); // Defaults — will fail validation in Program.cs

        try
        {
            var json = File.ReadAllText(ConfigPath);
            return JsonSerializer.Deserialize<ClientAgentConfig>(json, JsonOpts)
                   ?? new ClientAgentConfig();
        }
        catch (Exception ex)
        {
            // Log to Event Log since ILogger isn't set up yet at this point.
            System.Diagnostics.EventLog.WriteEntry(
                "BiometricClientAgent",
                $"Failed to load config from {ConfigPath}: {ex.Message}",
                System.Diagnostics.EventLogEntryType.Warning);

            return new ClientAgentConfig();
        }
    }

    /// <summary>
    /// Called by AgentService after registration to write the config file
    /// that ClientAgent will read on next launch.
    /// </summary>
    public static void Save(ClientAgentConfig config)
    {
        var dir = Path.GetDirectoryName(ConfigPath)!;
        Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(config, new JsonSerializerOptions
        {
            WriteIndented = true,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase
        });

        File.WriteAllText(ConfigPath, json);
    }

    public static string GetConfigPath() => ConfigPath;
}
