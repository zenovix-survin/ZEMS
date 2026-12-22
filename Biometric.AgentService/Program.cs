using Biometric.AgentService;
using Biometric.AgentService.Configuration;
using Biometric.AgentService.Services;
using Serilog;

var builder = Host.CreateApplicationBuilder(args);

var logDirectory = Path.Combine(
    Environment.GetFolderPath(
        Environment.SpecialFolder.CommonApplicationData),
    "BiometricAgent","Logs","AgentService");

Directory.CreateDirectory(logDirectory);

var fileLogger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .MinimumLevel.Override(
        "Microsoft",
        Serilog.Events.LogEventLevel.Warning)
    .Enrich.FromLogContext()
    .WriteTo.File(
        Path.Combine(logDirectory, "agent-service-.log"),
        rollingInterval: RollingInterval.Day,
        retainedFileCountLimit: 14,
        fileSizeLimitBytes: 10 * 1024 * 1024,
        rollOnFileSizeLimit: true,
        outputTemplate:
            "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} " +
            "[{Level:u3}] [{SourceContext}] " +
            "{Message:lj}{NewLine}{Exception}")
    .CreateLogger();

builder.Logging.AddSerilog(
    fileLogger,
    dispose: true);

// ── Windows Service hosting ────────────────────────────────────────────────
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "Biometric Agent Service";
});

// ── Configuration ──────────────────────────────────────────────────────────
builder.Services.Configure<AgentServiceConfig>(
    builder.Configuration.GetSection(AgentServiceConfig.SectionName));

// ── HTTP client ────────────────────────────────────────────────────────────
// BaseAddress is set dynamically in services because it comes from credentials.
// For now we bind it from configuration.
var apiBaseUrl = builder.Configuration[$"{AgentServiceConfig.SectionName}:ApiBaseUrl"] ?? "";
builder.Services.AddHttpClient<Worker>(client =>
{
    if (!string.IsNullOrWhiteSpace(apiBaseUrl))
    {
        client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
        client.Timeout = TimeSpan.FromSeconds(30);
    }
});

// Plain HttpClient for services (not typed).
builder.Services.AddSingleton(sp =>
{
    var client = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
    if (!string.IsNullOrWhiteSpace(apiBaseUrl))
        client.BaseAddress = new Uri(apiBaseUrl.TrimEnd('/') + "/");
    return client;
});

builder.Services.AddSingleton(sp =>
    sp.GetRequiredService<
        Microsoft.Extensions.Options.IOptions<AgentServiceConfig>>().Value);

builder.Services.AddSingleton<LiveScreenSignalQueue>();
builder.Services.AddHostedService<AgentPipeServer>();
builder.Services.AddHostedService<LiveScreenConnectionService>();

// ── Service registrations ──────────────────────────────────────────────────
builder.Services.AddSingleton<CredentialStore>();
builder.Services.AddSingleton<DeviceRegistrationService>();
builder.Services.AddSingleton<ClientAgentWatcher>();

// ── Worker ─────────────────────────────────────────────────────────────────
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
