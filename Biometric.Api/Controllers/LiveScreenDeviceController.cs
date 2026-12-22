using BiometricSystem.Biometric.Api.Configuration;
using BiometricSystem.Biometric.Api.Services;
using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using static BiometricSystem.Biometric.Application.DTOs.LiveScreenDto;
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
    private readonly LiveScreenReadiness _readiness;

    public LiveScreenDeviceController(
        AppDbContext context,
        DeviceAuthenticationService authentication,
        LiveScreenSessionRegistry sessions,
        DeviceConnectionRegistry connections,
        MediaAuthorizationService mediaAuthorization,
        IOptions<LiveScreenOptions> options, LiveScreenReadiness readiness)
    {
        _context = context;
        _authentication = authentication;
        _sessions = sessions;
        _connections = connections;
        _mediaAuthorization = mediaAuthorization;
        _options = options.Value;
        _readiness = readiness;
    }

    public sealed record PollRequest(
        bool Ready,
        DateTime? AuthorizationRevision,
        bool Locked = false,
        List<LiveScreenMonitorDto>? Monitors = null);
    public sealed record PublishRequest(Guid SessionId);

    private Task<BiometricSystem.Biometric.Domain.Entities.EmployeeComputerMapping?> GetMapping(DeviceIdentity id, CancellationToken ct) =>
        _context.EmployeeComputerMappings.AsNoTracking().SingleOrDefaultAsync(x => x.IsActive &&
            x.EmployeeId == id.EmployeeId && x.ComputerDeviceId == id.DeviceId, ct);

    [HttpPost("pending")]
    public async Task<IActionResult> GetPendingRequest([FromBody] PollRequest request, CancellationToken ct)
    {
        var id = await ResolveIdentityAsync(ct);
        if (id == null) return Unauthorized();
        var mapping = await GetMapping(id, ct);
        var authorized = mapping != null && _readiness.Authorized(mapping) &&
            _options.EnableSessionRequests && _connections.IsConnected(id.DeviceId);
        if (!authorized || request.Locked || !request.Ready)
        {
            if (mapping != null && request.Locked)
            {
                _readiness.Renew(mapping, request.Monitors, isLocked: true);
            }
            else
            {
                _readiness.Clear(id.DeviceId);
            }

            var previous = _sessions.GetDeviceSession(id.DeviceId, id.EmployeeId);
            if (previous != null)
            {
                _sessions.StopDeviceSession(previous.SessionId, id.DeviceId, id.EmployeeId);
                _mediaAuthorization.RevokeSession(previous.SessionId);
            }
            return Ok(new { authorized, authorizationRevision = mapping?.LiveScreenAuthorizedAtUtc, session = (object?)null });
        }
        _readiness.Renew(mapping!, request.Monitors, isLocked: false);
        var session = _sessions.GetDeviceSession(id.DeviceId, id.EmployeeId);
        return Ok(new { authorized, authorizationRevision = mapping!.LiveScreenAuthorizedAtUtc, session });
    }

    [HttpPost("publish")]
    public async Task<IActionResult> Publish([FromBody] PublishRequest request, CancellationToken ct)
    {
        var id = await ResolveIdentityAsync(ct);
        if (id == null) return Unauthorized();
        var mapping = await GetMapping(id, ct);
        if (mapping == null || !_readiness.Authorized(mapping) ||
            !_readiness.IsReady(id.DeviceId, id.EmployeeId, mapping.Id)) return Forbid();
        var s = _sessions.BeginPublishing(request.SessionId, id.DeviceId, id.EmployeeId);
        if (s == null) return Conflict();
        try
        {
            var grant = _mediaAuthorization.IssueGrant(s.SessionId, s.AdministratorId, "publish");
            Response.Headers.CacheControl = "no-store";
            return Ok(new { grant.Token, grant.ExpiresAtUtc, url = $"{_options.MediaPublicBaseUrl.TrimEnd('/')}/{grant.Path}/whip" });
        }
        catch (InvalidOperationException)
        {
            _sessions.StopDeviceSession(s.SessionId, id.DeviceId, id.EmployeeId);
            return Conflict();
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

        _readiness.Clear(identity.DeviceId);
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