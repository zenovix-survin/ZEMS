using System.Diagnostics;
using Biometric.AgentService.Configuration;
using Microsoft.Extensions.Logging;

namespace Biometric.AgentService.Services;

/// <summary>
/// Monitors whether the ClientAgent (desktop tray application) is running in
/// the employee's interactive session, and starts or restarts it when necessary.
///
/// Session 0 Isolation note:
///  Windows Services run in Session 0 (no desktop access).
///  ClientAgent must run in the user's interactive session (Session 1+).
///  We launch ClientAgent using CreateProcessAsUser / WTSQueryUserToken
///  so it runs in the correct session with the user's credentials.
///
///  For initial implementation we use Process.Start with the UseShellExecute=true
///  which works when the service is running under a user account (not LocalSystem).
///  The production implementation should use WTS APIs via P/Invoke.
/// </summary>
public sealed class ClientAgentWatcher
{
    private readonly AgentServiceConfig _config;
    private readonly ILogger<ClientAgentWatcher> _logger;
    private const string ClientAgentProcessName = "BiometricClientAgent";

    public ClientAgentWatcher(
        AgentServiceConfig config,
        ILogger<ClientAgentWatcher> logger)
    {
        _config = config;
        _logger = logger;
    }

    public async Task RunAsync(CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(_config.ClientAgentExePath))
        {
            _logger.LogWarning(
                "ClientAgentWatcher: ClientAgentExePath not configured — watcher disabled.");
            return;
        }

        _logger.LogInformation(
            "ClientAgentWatcher started. CheckInterval={Interval}s",
            _config.ClientAgentWatchIntervalSeconds);

        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(_config.ClientAgentWatchIntervalSeconds));

        while (!ct.IsCancellationRequested && await timer.WaitForNextTickAsync(ct))
        {
            try
            {
                EnsureClientAgentRunning();
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "ClientAgentWatcher: error checking ClientAgent");
            }
        }

        _logger.LogInformation("ClientAgentWatcher stopped.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Process check and launch
    // ─────────────────────────────────────────────────────────────────────────

    private void EnsureClientAgentRunning()
    {
        var processes = Process.GetProcessesByName(ClientAgentProcessName);

        if (processes.Length > 0)
        {
            // ClientAgent is running — nothing to do.
            foreach (var p in processes) p.Dispose();
            return;
        }

        _logger.LogInformation(
            "ClientAgentWatcher: ClientAgent not running — attempting to start.");

        if (!File.Exists(_config.ClientAgentExePath))
        {
            _logger.LogWarning(
                "ClientAgentWatcher: ClientAgent executable not found at {Path}",
                _config.ClientAgentExePath);
            return;
        }

        // TODO (production): Use WTSQueryUserToken + CreateProcessAsUser to
        // launch the process specifically in the active interactive session (Session 1+).
        // The current implementation calls ShellExecute which works in dev/test when
        // the service is not running as LocalSystem.
        //
        // See: https://docs.microsoft.com/en-us/windows/win32/api/wtsapi32/nf-wtsapi32-wtsqueryusertoken
        //
        LaunchClientAgentViaShell();
    }

    private void LaunchClientAgentViaShell()
    {
        try
        {
            var psi = new ProcessStartInfo
            {
                FileName = _config.ClientAgentExePath,
                UseShellExecute = true,
                WindowStyle = ProcessWindowStyle.Hidden
            };

            using var proc = Process.Start(psi);
            if (proc != null)
            {
                _logger.LogInformation(
                    "ClientAgentWatcher: ClientAgent started (PID {Pid})", proc.Id);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "ClientAgentWatcher: failed to start ClientAgent at {Path}",
                _config.ClientAgentExePath);
        }
    }
}
