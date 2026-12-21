using BiometricSystem.Biometric.Api.Configuration;
using BiometricSystem.Biometric.Api.Hubs;
using BiometricSystem.Biometric.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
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

    private readonly ILogger<LiveScreenController> _logger;

    public LiveScreenController(
      LiveScreenAvailabilityService availability,
      LiveScreenSessionRegistry sessions,
      DeviceConnectionRegistry connections,
      IHubContext<DeviceConnectionHub> deviceHub,
      IOptions<LiveScreenOptions> options,
      MediaAuthorizationService mediaAuthorization,
      ILogger<LiveScreenController> logger)
    {
        _availability = availability;
        _sessions = sessions;
        _connections = connections;
        _deviceHub = deviceHub;
        _options = options.Value;
        _mediaAuthorization = mediaAuthorization;
        _logger = logger;
    }

    [HttpGet("employees")]
    public async Task<IActionResult> GetEmployees(
        CancellationToken ct)
    {
        return Ok(
            await _availability.GetEmployeesAsync(ct));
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

        if (!employee.IsLiveViewAvailable)
            return Conflict(new { message = "Employee has not authorized and selected a sharing source." });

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