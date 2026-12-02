using Biometric.AgentService;
using Biometric.AgentService.Configuration;
using Biometric.AgentService.Services;

var builder = Host.CreateApplicationBuilder(args);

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

builder.Services.AddHostedService<AgentPipeServer>();

// ── Service registrations ──────────────────────────────────────────────────
builder.Services.AddSingleton<CredentialStore>();
builder.Services.AddSingleton<DeviceRegistrationService>();
builder.Services.AddSingleton<ClientAgentWatcher>();

// ── Worker ─────────────────────────────────────────────────────────────────
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();
