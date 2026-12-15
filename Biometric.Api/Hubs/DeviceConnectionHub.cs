using BiometricSystem.Biometric.Api.Services;
using Microsoft.AspNetCore.SignalR;

namespace BiometricSystem.Biometric.Api.Hubs;

public sealed class DeviceConnectionHub : Hub
{
    private readonly DeviceAuthenticationService _authentication;
    private readonly DeviceConnectionRegistry _registry;
    private readonly ILogger<DeviceConnectionHub> _logger;

    public DeviceConnectionHub(
        DeviceAuthenticationService authentication,
        DeviceConnectionRegistry registry,
        ILogger<DeviceConnectionHub> logger)
    {
        _authentication = authentication;
        _registry = registry;
        _logger = logger;
    }

    public override async Task OnConnectedAsync()
    {
        var httpContext = Context.GetHttpContext();

        var authorization = httpContext?
            .Request.Headers.Authorization.ToString();

        if (string.IsNullOrWhiteSpace(authorization) ||
            !authorization.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase))
        {
            Context.Abort();
            return;
        }

        var token = authorization[7..].Trim();

        var deviceId = await _authentication
            .AuthenticateAsync(
                token,
                Context.ConnectionAborted);

        if (deviceId == null)
        {
            Context.Abort();
            return;
        }

        Context.Items["DeviceId"] = deviceId.Value;

        _registry.Register(
            deviceId.Value,
            Context.ConnectionId);

        _logger.LogInformation(
            "Device connected. DeviceId={DeviceId}",
            deviceId.Value);

        await base.OnConnectedAsync();
    }

    public object Ping()
    {
        if (!Context.Items.TryGetValue(
                "DeviceId", out var value) || value is not int deviceId)
        {
            throw new HubException("Device is not authenticated.");
        }

        if (_registry.GetConnection(deviceId)?
                .ConnectionId != Context.ConnectionId)
        {
            Context.Abort();

            throw new HubException("Device connection has been replaced.");
        }

        return new
        {
            DeviceId = deviceId,
            Status = "Connected",
            ServerTimeUtc = DateTime.UtcNow
        };
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        if (Context.Items.TryGetValue(
                "DeviceId", out var value) && value is int deviceId)
        {
            _registry.Unregister(deviceId, Context.ConnectionId);

            _logger.LogInformation("Device disconnected. DeviceId={DeviceId}",
                deviceId);
        }

        await base.OnDisconnectedAsync(exception);
    }
}