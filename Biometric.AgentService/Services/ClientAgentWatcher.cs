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
        if (string.IsNullOrWhiteSpace(_config.ClientAgentExePath) ||
            !File.Exists(_config.ClientAgentExePath))
        {
            _logger.LogWarning(
                "ClientAgent executable not found: {Path}",
                _config.ClientAgentExePath);

            return;
        }

        var activeSessions = SessionLauncher.GetActiveSessionIds();

        foreach (uint sessionId in activeSessions)
        {
            if (IsClientAgentRunningInSession(sessionId))
                continue;

            try
            {
                _logger.LogInformation(
                    "Starting ClientAgent in Windows session {SessionId}.",
                    sessionId);

                SessionLauncher.LaunchInSession(
                    _config.ClientAgentExePath,
                    sessionId);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Could not start ClientAgent in session {SessionId}.",
                    sessionId);
            }
        }
    }

    private static bool IsClientAgentRunningInSession(uint sessionId)
    {
        foreach (var process in Process.GetProcessesByName(
                     "BiometricClientAgent"))
        {
            using (process)
            {
                try
                {
                    if ((uint)process.SessionId == sessionId)
                        return true;
                }
                catch
                {
                    // Process may have exited while checking.
                }
            }
        }

        return false;
    }

    //private void LaunchClientAgentViaShell()
    //{
    //    try
    //    {
    //        var psi = new ProcessStartInfo
    //        {
    //            FileName = _config.ClientAgentExePath,
    //            UseShellExecute = true,
    //            WindowStyle = ProcessWindowStyle.Hidden
    //        };

    //        using var proc = Process.Start(psi);
    //        if (proc != null)
    //        {
    //            _logger.LogInformation(
    //                "ClientAgentWatcher: ClientAgent started (PID {Pid})", proc.Id);
    //        }
    //    }
    //    catch (Exception ex)
    //    {
    //        _logger.LogError(ex,
    //            "ClientAgentWatcher: failed to start ClientAgent at {Path}",
    //            _config.ClientAgentExePath);
    //    }
    //}     
}
//This checks all active Windows sessions, including active RDP sessions. The existing watcher timer checks again periodically,
//so a newly logged-in or reconnected session can be picked up.
