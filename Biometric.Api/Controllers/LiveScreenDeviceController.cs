using BiometricSystem.Biometric.Api.Configuration;
using BiometricSystem.Biometric.Api.Services;
using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
//This controller will validate the device token, check the assigned employee and verify the Windows username before delivering a live viewing request.
namespace BiometricSystem.Biometric.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/live-screen/device")]
public sealed class LiveScreenDeviceController : ControllerBase
{
    private readonly AppDbContext _context;

    private readonly DeviceAuthenticationService _authentication;

    private readonly LiveScreenSessionRegistry _sessions;

    private readonly DeviceConnectionRegistry _connections;

    private readonly MediaAuthorizationService _mediaAuthorization;

    private readonly LiveScreenOptions _options;

    public LiveScreenDeviceController(
        AppDbContext context,
        DeviceAuthenticationService authentication,
        LiveScreenSessionRegistry sessions,
        DeviceConnectionRegistry connections,
        MediaAuthorizationService mediaAuthorization,
        IOptions<LiveScreenOptions> options)
    {
        _context = context;
        _authentication = authentication;
        _sessions = sessions;
        _connections = connections;
        _mediaAuthorization = mediaAuthorization;
        _options = options.Value;
    }

    [HttpPost("pending")]
    public async Task<IActionResult> GetPendingRequest(
      CancellationToken ct)
    {
        try
        {
            var identity = await ResolveIdentityAsync(ct);

            if (identity == null)
                return Unauthorized();

            if (!_options.EnableSessionRequests ||
                !_connections.IsConnected(identity.DeviceId))
            {
                return NoContent();
            }

            var session = _sessions.GetDevicePendingRequest(
                identity.DeviceId,
                identity.EmployeeId);

            if (session == null)
                return NoContent();

            return Ok(new
            {
                session.SessionId,
                session.EmployeeId,
                session.MonitorIndex,
                session.FramesPerSecond,
                session.ExpiresAtUtc
            });
        }
        catch (OperationCanceledException)
            when (HttpContext.RequestAborted.IsCancellationRequested)
        {
            // The requesting client disconnected or canceled
            // the HTTP request. No further response is required.
            return new EmptyResult();
        }
    }

    [HttpPost("stop")]
    public async Task<IActionResult> StopRequest(
        [FromBody] StopDeviceRequest request,
        CancellationToken ct)
    {
        var identity = await ResolveIdentityAsync(ct);

        if (identity == null)
            return Unauthorized();

        var stopped = _sessions.StopDeviceSession(
            request.SessionId,
            identity.DeviceId,
            identity.EmployeeId);

        if (!stopped)
            return NotFound();

        _mediaAuthorization.RevokeSession(
            request.SessionId);

        return NoContent();
    }

    private async Task<DeviceIdentity?> ResolveIdentityAsync(
        CancellationToken ct)
    {
        var authorization =
            Request.Headers.Authorization.ToString();

        if (!authorization.StartsWith(
                "Bearer ",
                StringComparison.OrdinalIgnoreCase))
        {
            return null;
        }

        var token = authorization[7..].Trim();

        var deviceId = await _authentication
            .AuthenticateAsync(token, ct);

        if (deviceId == null)
            return null;

        var windowsUser =
            Request.Headers["X-Agent-Windows-User"]
                .ToString();

        var sessionHeader =
            Request.Headers["X-Agent-Session-Id"]
                .ToString();

        if (!uint.TryParse(sessionHeader, out var sessionId) ||
            sessionId == 0)
        {
            return null;
        }

        if (string.IsNullOrWhiteSpace(windowsUser))
            return null;

        var mappings = await _context
            .EmployeeComputerMappings
            .AsNoTracking()
            .Where(x =>
                x.ComputerDeviceId == deviceId.Value &&
                x.IsActive &&
                x.Employee != null &&
                x.Employee.IsActive &&
                x.ComputerDevice != null &&
                x.ComputerDevice.IsActive)
            .Select(x => new
            {
                x.EmployeeId,
                x.WindowsUserName,
                MachineName = x.ComputerDevice!.MachineName
            })
            .Take(2)
            .ToListAsync(ct);

        if (mappings.Count != 1)
            return null;

        var mapping = mappings[0];

        if (!WindowsIdentityMatcher.IsMatch(
                mapping.WindowsUserName,
                windowsUser,
                mapping.MachineName))
        {
            return null;
        }

        return new DeviceIdentity(
            deviceId.Value,
            mapping.EmployeeId);
    }

    public sealed class StopDeviceRequest
    {
        public Guid SessionId { get; set; }
    }

    private sealed record DeviceIdentity(
        int DeviceId,
        int EmployeeId);
}