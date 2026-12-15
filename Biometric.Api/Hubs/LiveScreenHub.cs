using System.Security.Claims;
using BiometricSystem.Biometric.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace BiometricSystem.Biometric.Api.Hubs;

[Authorize(Roles = "Admin")]
public sealed class LiveScreenHub : Hub
{
    private readonly LiveScreenSessionRegistry _sessions;

    public LiveScreenHub(LiveScreenSessionRegistry sessions)
    {
        _sessions = sessions;
    }

    public override async Task OnConnectedAsync()
    {
        await Clients.Caller.SendAsync("ConnectionEstablished",
            new
            {
                ConnectionId = Context.ConnectionId,
                ConnectedAtUtc = DateTime.UtcNow
            });

        await base.OnConnectedAsync();
    }

    public object Ping()
    {
        return new
        {
            Status = "Connected",
            ServerTimeUtc = DateTime.UtcNow
        };
    }

    public object GetMySessions()
    {
        var adminId = Context.User?.FindFirstValue(
            ClaimTypes.NameIdentifier);

        if (string.IsNullOrWhiteSpace(adminId))
            throw new HubException("Unauthorized.");

        return _sessions.GetActiveSessions(adminId);
    }
}