using Biometric.AgentService;

var builder = Host.CreateApplicationBuilder(args);

// Enabling Windows Service hosting
builder.Services.AddWindowsService(options =>
{
    options.ServiceName = "Biometric Agent Service";
});
builder.Services.AddHostedService<Worker>();

var host = builder.Build();
host.Run();