using BiometricSystem.Biometric.Api.Configuration;
using BiometricSystem.Biometric.Api.Hubs;
using BiometricSystem.Biometric.Api.Services;
using BiometricSystem.Biometric.Application.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using System.Security.Claims;
using static BiometricSystem.Biometric.Application.DTOs.LiveScreenDto;

namespace BiometricSystem.Biometric.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/live-screen")]
public sealed class LiveScreenController : ControllerBase
{
    private readonly LiveScreenAvailabilityService _availability;
    private readonly LiveScreenSessionRegistry _sessions;
    private readonly DeviceConnectionRegistry _connections;

    private readonly IHubContext<DeviceConnectionHub> _deviceHub;

    private readonly LiveScreenOptions _options;

    private readonly MediaAuthorizationService _mediaAuthorization;
    private readonly LiveScreenReadiness _readiness;
    private readonly AppDbContext _db;

    private readonly ILogger<LiveScreenController> _logger;

    public LiveScreenController(
      LiveScreenAvailabilityService availability,
      LiveScreenSessionRegistry sessions,
      DeviceConnectionRegistry connections,
      IHubContext<DeviceConnectionHub> deviceHub,
      IOptions<LiveScreenOptions> options,
      MediaAuthorizationService mediaAuthorization,
      LiveScreenReadiness readiness,
      AppDbContext db,
      ILogger<LiveScreenController> logger)
    {
        _availability = availability;
        _sessions = sessions;
        _connections = connections;
        _deviceHub = deviceHub;
        _options = options.Value;
        _mediaAuthorization = mediaAuthorization;
        _readiness = readiness;
        _db = db;
        _logger = logger;
    }

    [HttpGet("employees")]
    public async Task<IActionResult> GetEmployees(
    CancellationToken ct)
    {
        try
        {
            var employees =
                await _availability.GetEmployeesAsync(ct);

            return Ok(employees);
        }
        catch (OperationCanceledException)
            when (HttpContext.RequestAborted.IsCancellationRequested)
        {
            // The client disconnected or cancelled the request.
            return new EmptyResult();
        }
    }

    [HttpGet("employees/{employeeId:int}")]
    public async Task<IActionResult> GetEmployee(
        int employeeId,
        CancellationToken ct)
    {
        var employee =
            await _availability.GetEmployeeAsync(
                employeeId, ct);

        if (employee == null)
            return NotFound();

        return Ok(employee);
    }

    [HttpGet("devices/connected")]  //to verify real-time connectivity
    public IActionResult GetConnectedDevices()
    {
        var devices = _connections
            .GetConnectedDevices()
            .Select(x => new
            {
                x.DeviceId,
                x.ConnectedAtUtc,
                IsConnected = true
            })
            .ToList();

        return Ok(devices);
    }

    public sealed record AdminAuthorizationRequest(bool Enabled);

    [HttpPost("employees/{employeeId:int}/authorization")]
    public async Task<IActionResult> SetEmployeeAuthorization(
        int employeeId,
        [FromBody] AdminAuthorizationRequest request,
        CancellationToken ct)
    {
        var adminId = GetAdministratorId();
        if (string.IsNullOrWhiteSpace(adminId)) return Unauthorized();
        if (!_options.Enabled && request.Enabled)
            return Conflict(new { message = "Live screen monitoring is disabled in server configuration." });

        var rows = await _db.EmployeeComputerMappings
            .Where(x => x.EmployeeId == employeeId && x.IsActive &&
                x.Employee != null && x.Employee.IsActive &&
                x.ComputerDevice != null && x.ComputerDevice.IsActive)
            .Take(2)
            .ToListAsync(ct);

        if (rows.Count != 1)
            return NotFound(new { message = "No unique active employee-device assignment found." });

        var mapping = rows[0];
        mapping.LiveScreenAuthorizedAtUtc = request.Enabled ? DateTime.UtcNow : null;
        mapping.LiveScreenAuthorizedAssignmentUtc = request.Enabled ? mapping.AssignedAtUtc : null;
        mapping.LiveScreenPolicyVersion = request.Enabled ? _options.PolicyVersion : null;
        await _db.SaveChangesAsync(ct);

        _logger.LogInformation(
            "Admin {AdminId} set live screen authorization={Enabled} for Employee={EmployeeId}, Device={DeviceId}",
            adminId, request.Enabled, mapping.EmployeeId, mapping.ComputerDeviceId);

        if (!request.Enabled)
        {
            _readiness.Clear(mapping.ComputerDeviceId);
            var active = _sessions.GetDeviceSession(mapping.ComputerDeviceId, mapping.EmployeeId);
            if (active != null)
            {
                _sessions.StopDeviceSession(active.SessionId, mapping.ComputerDeviceId, mapping.EmployeeId);
                _mediaAuthorization.RevokeSession(active.SessionId);
                var conn = _connections.GetConnection(mapping.ComputerDeviceId);
                if (conn != null)
                {
                    try
                    {
                        await _deviceHub.Clients.Client(conn.ConnectionId)
                            .SendAsync("LiveViewStopped", active.SessionId, ct);
                    }
                    catch (Exception ex)
                    {
                        _logger.LogWarning(ex, "Unable to notify device of revocation. Session={SessionId}", active.SessionId);
                    }
                }
            }
        }

        return NoContent();
    }

    [HttpPost("sessions/start")]
    public async Task<IActionResult> StartSession(
    [FromBody] StartLiveScreenRequestDto request, CancellationToken ct)
    {
        if (!_options.Enabled || !_options.EnableSessionRequests)
        {
            return StatusCode(503, new
            {
                message = "Live screen requests are disabled."
            });
        }

        var adminId = GetAdministratorId();

        if (string.IsNullOrWhiteSpace(adminId))
            return Unauthorized();

        if (request.EmployeeId <= 0 ||
            request.MonitorIndex < 0 ||
            request.FramesPerSecond <= 0 ||
            request.FramesPerSecond >
                _options.MaxFramesPerSecond)
        {
            return BadRequest(new
            {
                message = "Invalid live screen request."
            });
        }

        var employee = await _availability
            .GetEmployeeAsync(request.EmployeeId, ct);

        if (employee == null)
        {
            return NotFound(new
            {
                message = "No unique active employee-device assignment found."
            });
        }

        if (!employee.IsDeviceOnline ||
            !employee.IsDeviceConnected ||
            !employee.IsClientAgentOnline)
        {
            return Conflict(new
            {
                message = "Employee device or ClientAgent is offline."
            });
        }

        if (employee.IsLocked)
        {
            return Conflict(new
            {
                message = "Employee session is currently locked."
            });
        }

        // One-click admin-consented model: starting a stream automatically records
        // authorization for the active mapping and renews the readiness lease.
        if (!employee.SharingAuthorized)
        {
            var mapping = await _db.EmployeeComputerMappings
                .SingleOrDefaultAsync(x => x.Id == employee.MappingId && x.IsActive, ct);

            if (mapping == null)
            {
                return NotFound(new
                {
                    message = "No unique active employee-device assignment found."
                });
            }

            mapping.LiveScreenAuthorizedAtUtc = DateTime.UtcNow;
            mapping.LiveScreenAuthorizedAssignmentUtc = mapping.AssignedAtUtc;
            mapping.LiveScreenPolicyVersion = _options.PolicyVersion;
            await _db.SaveChangesAsync(ct);

            _readiness.Renew(mapping, employee.Monitors, isLocked: false);

            _logger.LogInformation(
                "Admin {AdminId} auto-enabled live screen policy on StartSession. Employee={EmployeeId}, Device={DeviceId}, Monitor={MonitorIndex}",
                adminId, mapping.EmployeeId, mapping.ComputerDeviceId, request.MonitorIndex);
        }

        var connection = _connections
            .GetConnection(employee.DeviceId);

        if (connection == null)
        {
            return Conflict(new
            {
                message = "Employee device is disconnected."
            });
        }

        LiveScreenSessionDto session;

        try
        {
            session = _sessions.CreateRequest(
                employee.EmployeeId,
                employee.DeviceId,
                adminId,
                request.MonitorIndex,
                request.FramesPerSecond);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new
            {
                message = ex.Message
            });
        }

        try
        {
            await _deviceHub.Clients
                .Client(connection.ConnectionId)
                .SendAsync(
                    "LiveViewRequested",
                    session.SessionId,
                    session.EmployeeId,
                    session.ExpiresAtUtc,
                    ct);
        }
        catch (Exception ex)
        {
            _sessions.StopSession(
                session.SessionId,
                adminId);

            _mediaAuthorization.RevokeSession(
                session.SessionId);

            if (ct.IsCancellationRequested)
                throw;

            _logger.LogWarning(
                ex,
                "Unable to dispatch live viewing request. Session={SessionId}",
                session.SessionId);

            return StatusCode(503, new
            {
                message = "Unable to dispatch the device request."
            });
        }

        return AcceptedAtAction(
            nameof(GetSession),
            new
            {
                sessionId = session.SessionId
            },
            session);
    }

    [HttpGet("sessions/active")]
    public IActionResult GetActiveSessions()
    {
        var adminId = GetAdministratorId();

        if (adminId == null)
            return Unauthorized();

        return Ok(
            _sessions.GetActiveSessions(adminId));
    }

    [HttpGet("sessions/{sessionId:guid}")]
    public IActionResult GetSession(Guid sessionId)
    {
        var adminId = GetAdministratorId();

        if (adminId == null)
            return Unauthorized();

        var session = _sessions.GetSession(
            sessionId, adminId);

        if (session == null)
            return NotFound();

        return Ok(session);
    }

    [HttpPost("sessions/{sessionId:guid}/stop")]
    public async Task<IActionResult> StopSession(
      Guid sessionId,
      CancellationToken ct)
    {
        var adminId = GetAdministratorId();

        if (string.IsNullOrWhiteSpace(adminId))
            return Unauthorized();

        var session = _sessions.GetSession(
            sessionId,
            adminId);

        if (session == null)
            return NotFound();

        if (!_sessions.StopSession(sessionId, adminId))
            return NotFound();

        _mediaAuthorization.RevokeSession(sessionId);

        var connection = _connections
            .GetConnection(session.DeviceId);

        if (connection != null)
        {
            try
            {
                await _deviceHub.Clients
                    .Client(connection.ConnectionId)
                    .SendAsync(
                        "LiveViewStopped",
                        sessionId,
                        ct);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "Unable to dispatch stop command. Session={SessionId}",
                    sessionId);
            }
        }

        return NoContent();
    }
    [HttpPost("sessions/{sessionId:guid}/viewer")]
    public IActionResult Viewer(Guid sessionId)
    {
        var id = GetAdministratorId();
        if (id == null) return Unauthorized();
        try
        {
            var grant = _mediaAuthorization.IssueGrant(sessionId, id, "read");
            Response.Headers.CacheControl = "no-store";
            return Ok(new { grant.Token, grant.ExpiresAtUtc, url = $"{_options.MediaPublicBaseUrl.TrimEnd('/')}/{grant.Path}/whep" });
        }
        catch (InvalidOperationException) { return Conflict(new { message = "Live media is not available." }); }
    }

    private string? GetAdministratorId()
    {
        return User.FindFirstValue(
            ClaimTypes.NameIdentifier);
    }
}