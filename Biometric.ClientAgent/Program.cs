using Biometric.ClientAgent.Models;
using Biometric.ClientAgent.Services;
using Microsoft.Extensions.Logging;

namespace Biometric.ClientAgent;

/// <summary>
/// Entry point for the Biometric ClientAgent — a WinForms tray application that
/// runs invisibly in the employee's interactive desktop session and monitors activity.
///
/// Design:
///  • No visible window on startup. Only a system-tray icon (if enabled by policy).
///  • Monitoring loops run in a background Task driven by MonitoringOrchestrator.
///  • Closing the tray icon sends a graceful shutdown signal.
/// </summary>
internal static class Program
{
    [STAThread]
    static void Main()
    {
        // ── Single-instance guard ──────────────────────────────────────────
        using var mutex = new System.Threading.Mutex(true, "Local\\BiometricClientAgent", out bool isFirst);

        if (!isFirst)
        {
            // Another instance is already running in this session — exit silently.
            return;
        }

        // ── Load configuration ─────────────────────────────────────────────
        var config = ConfigurationLoader.Load();

        if (string.IsNullOrWhiteSpace(config.PipeName))
        {
            MessageBox.Show(
                "Biometric ClientAgent is not configured.",
                "Biometric Agent",
                MessageBoxButtons.OK,
                MessageBoxIcon.Warning);

            return;
        }

        // ── Logging ────────────────────────────────────────────────────────
        using var loggerFactory = LoggerFactory.Create(builder =>
        {
            builder.SetMinimumLevel(LogLevel.Information);
            builder.AddConsole();   // visible when debugging
            builder.AddEventLog(settings =>
            {
                settings.SourceName = "BiometricClientAgent";
            });
        });

        var logger = loggerFactory.CreateLogger("Program");

        // ── HTTP client ────────────────────────────────────────────────────
        using var http = new HttpClient(new AgentPipeHttpHandler())
        {
            BaseAddress = new Uri("http://agent.local/"),
            Timeout = TimeSpan.FromSeconds(60)
        };

        // ── Staging directory (local screenshot buffer) ────────────────────
        var stagingDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BiometricAgent", "Screenshots");

        // ── CancellationToken for graceful shutdown ─────────────────────────
        using var cts = new CancellationTokenSource();

        // ── Start monitoring in background ─────────────────────────────────
        var orchestrator = new MonitoringOrchestrator(
            config, http, stagingDir, loggerFactory);

        var monitoringTask = orchestrator.RunAsync(cts.Token);

        // ── WinForms application loop (tray icon) ──────────────────────────
        ApplicationConfiguration.Initialize();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);

        using var trayForm = new TrayForm(config, cts, logger);

        // Show startup notification if enabled.
        if (config.ShowStartupNotification)
        {
            trayForm.ShowStartupNotification();
        }

        Application.Run();  // Blocks until Application.Exit() is called.

        // ── Graceful shutdown ──────────────────────────────────────────────
        logger.LogInformation("ClientAgent shutting down...");
        cts.Cancel();

        try
        {
            monitoringTask.GetAwaiter().GetResult();
        }
        catch (OperationCanceledException) { /* expected */ }

        logger.LogInformation("ClientAgent stopped.");
    }
}
