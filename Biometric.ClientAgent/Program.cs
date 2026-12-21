using Biometric.ClientAgent.Models;
using Biometric.ClientAgent.Services;
using Microsoft.Extensions.Logging;
using Serilog;
using System.Runtime.InteropServices;

namespace Biometric.ClientAgent;

/// <summary>
/// Entry point for the Biometric ClientAgent tray application and its Chrome/Edge
/// Native Messaging mode. The browser launches this same executable with redirected
/// stdin/stdout; the normal interactive agent continues to run as a tray application.
/// </summary>
internal static class Program
{
    private const uint StdInputHandle = unchecked((uint)-10);
    private const uint StdOutputHandle = unchecked((uint)-11);
    private const uint FileTypePipe = 0x0003;

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern IntPtr GetStdHandle(uint nStdHandle);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern uint GetFileType(IntPtr hFile);

    [STAThread]
    static async Task Main()
    {
        // Chrome/Edge starts a separate instance of this executable and supplies
        // anonymous pipes for the Native Messaging protocol. The normal tray
        // process launched by Windows does not have both redirected pipe handles.
        if (IsNativeMessagingLaunch())
        {
            Environment.ExitCode = await BrowserNativeMessagingHost.RunAsync();
            return;
        }

        // ── Single-instance guard ──────────────────────────────────────────
        using var mutex = new System.Threading.Mutex(true, "Local\\BiometricClientAgent", out bool isFirst);
        if (!isFirst) return;

        var config = ConfigurationLoader.Load();
        if (string.IsNullOrWhiteSpace(config.PipeName))
        {
            MessageBox.Show("Biometric ClientAgent is not configured.", "Biometric Agent",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var logDirectory = Path.Combine(
            Environment.GetFolderPath(
                Environment.SpecialFolder.LocalApplicationData),
            "BiometricAgent",
            "Logs",
            "ClientAgent");

        Directory.CreateDirectory(logDirectory);

        using var fileLogger = new LoggerConfiguration()
            .MinimumLevel.Information()
            .Enrich.FromLogContext()
            .WriteTo.File(
                Path.Combine(logDirectory, "client-agent-.log"),
                rollingInterval: RollingInterval.Day,
                retainedFileCountLimit: 14,
                fileSizeLimitBytes: 10 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                outputTemplate:
                    "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} " +
                    "[{Level:u3}] [{SourceContext}] " +
                    "{Message:lj}{NewLine}{Exception}")
            .CreateLogger();

        using var loggerFactory =
            Microsoft.Extensions.Logging.LoggerFactory.Create(builder =>
            {
                builder.SetMinimumLevel(LogLevel.Information);

                builder.AddConsole();

                builder.AddEventLog(settings =>
                    settings.SourceName = "BiometricClientAgent");

                builder.AddSerilog(
                    fileLogger,
                    dispose: false);
            });

        var logger = loggerFactory.CreateLogger("Program");

        using var http = new HttpClient(new AgentPipeHttpHandler())
        {
            BaseAddress = new Uri("http://agent.local/"),
            Timeout = TimeSpan.FromSeconds(60)
        };

        var stagingDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "BiometricAgent", "Screenshots");

        using var cts = new CancellationTokenSource();
        var orchestrator = new MonitoringOrchestrator(config, http, stagingDir, loggerFactory);
        var monitoringTask = orchestrator.RunAsync(cts.Token);

        ApplicationConfiguration.Initialize();
        Application.EnableVisualStyles();
        Application.SetCompatibleTextRenderingDefault(false);
        using var trayForm = new TrayForm(config, cts, logger);

        using var liveScreenRequestMonitor =
    new LiveScreenRequestMonitor(
        http,
        loggerFactory.CreateLogger<LiveScreenRequestMonitor>(),
        cts.Token);

        trayForm.AddLiveScreenControls(liveScreenRequestMonitor.OpenControls);
        liveScreenRequestMonitor.Start();

        if (config.ShowStartupNotification) trayForm.ShowStartupNotification();
        Application.Run();

        logger.LogInformation("ClientAgent shutting down...");
        cts.Cancel();
        try { await monitoringTask; }
        catch (OperationCanceledException) { }
        logger.LogInformation("ClientAgent stopped.");
    }

    private static bool IsNativeMessagingLaunch()
    {
        var input = GetStdHandle(StdInputHandle);
        var output = GetStdHandle(StdOutputHandle);
        return input != IntPtr.Zero && input != new IntPtr(-1)
            && output != IntPtr.Zero && output != new IntPtr(-1)
            && GetFileType(input) == FileTypePipe
            && GetFileType(output) == FileTypePipe;
    }
}