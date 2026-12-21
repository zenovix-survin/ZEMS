using BiometricSystem.Biometric.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Api.Configuration;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace BiometricSystem.Biometric.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/employee/live-screen")]
public sealed class EmployeeLiveScreenController : ControllerBase
{
    private readonly LiveScreenAvailabilityService _availability;

    private readonly LiveScreenSessionRegistry _sessions;

    private readonly MediaAuthorizationService _mediaAuthorization;

    private readonly AppDbContext _db;
    private readonly LiveScreenReadiness _readiness;
    private readonly LiveScreenOptions _options;

    public EmployeeLiveScreenController(
        LiveScreenAvailabilityService availability,
        LiveScreenSessionRegistry sessions,
        MediaAuthorizationService mediaAuthorization, AppDbContext db, LiveScreenReadiness readiness, IOptions<LiveScreenOptions> options)
    {
        _availability = availability;
        _sessions = sessions;
        _mediaAuthorization = mediaAuthorization;
        _db = db; _readiness = readiness; _options = options.Value;
    }

    public sealed record AuthorizationRequest(bool Accepted, int PolicyVersion);

    [HttpPost("authorization")]
    public async Task<IActionResult> Authorization([FromBody] AuthorizationRequest request, CancellationToken ct)
    {
        var id = GetEmployeeId();
        if (id == null || User.IsInRole("Admin")) return Unauthorized();
        var rows = await _db.EmployeeComputerMappings.Where(x => x.EmployeeId == id && x.IsActive &&
            x.Employee != null && x.Employee.IsActive && x.ComputerDevice != null && x.ComputerDevice.IsActive).Take(2).ToListAsync(ct);
        if (rows.Count != 1) return Conflict();
        if (request.Accepted && (request.PolicyVersion != _options.PolicyVersion || !_options.Enabled)) return Conflict();
        var m = rows[0];
        m.LiveScreenAuthorizedAtUtc = request.Accepted ? DateTime.UtcNow : null;
        m.LiveScreenAuthorizedAssignmentUtc = request.Accepted ? m.AssignedAtUtc : null;
        m.LiveScreenPolicyVersion = request.Accepted ? _options.PolicyVersion : null;
        await _db.SaveChangesAsync(ct);
        _readiness.Clear(m.ComputerDeviceId);
        if (!request.Accepted)
        {
            var session = _sessions.GetDeviceSession(m.ComputerDeviceId, m.EmployeeId);
            if (session != null)
            {
                _sessions.StopDeviceSession(session.SessionId, m.ComputerDeviceId, m.EmployeeId);
                _mediaAuthorization.RevokeSession(session.SessionId);
            }
        }
        return NoContent();
    }

    [HttpGet("status")]
    public async Task<IActionResult> GetStatus(
        CancellationToken ct)
    {
        var employeeId = GetEmployeeId();

        if (employeeId == null)
            return Unauthorized();

        var employee = await _availability.GetEmployeeAsync(
            employeeId.Value, ct);

        if (employee == null)
        {
            return Ok(new
            {
                employeeId,
                machineName = (string?)null,
                deviceConnected = false,
                clientAgentOnline = false,
                status = "Unavailable",
                sessionId = (Guid?)null
            });
        }

        var session = _sessions.GetDeviceSession(
            employee.DeviceId,
            employee.EmployeeId);

        return Ok(new
        {
            employee.EmployeeId,
            employee.MachineName,
            deviceConnected = employee.IsDeviceConnected,
            clientAgentOnline = employee.IsClientAgentOnline,

            sharingAuthorized = employee.SharingAuthorized,
            policyVersion = _options.PolicyVersion,
            ready = employee.IsLiveViewAvailable,
            status = session != null
                ? session.Status.ToString()
                : employee.IsDeviceConnected &&
                  employee.IsClientAgentOnline &&
                  employee.IsDeviceOnline
                    ? "Idle"
                    : "Unavailable",

            sessionId = session?.SessionId
        });
    }

    [HttpPost("sessions/{sessionId:guid}/stop")]
    public async Task<IActionResult> StopRequest(
        Guid sessionId,
        CancellationToken ct)
    {
        var employeeId = GetEmployeeId();

        if (employeeId == null)
            return Unauthorized();

        var employee = await _availability.GetEmployeeAsync(
            employeeId.Value, ct);

        if (employee == null)
            return NotFound();

        var pending = _sessions.GetDeviceSession(
            employee.DeviceId,
            employee.EmployeeId);

        if (pending?.SessionId != sessionId)
            return NotFound();

        var mapping = await _db.EmployeeComputerMappings.SingleOrDefaultAsync(x => x.IsActive &&
            x.EmployeeId == employee.EmployeeId && x.ComputerDeviceId == employee.DeviceId, ct);
        if (mapping != null)
        {
            mapping.LiveScreenAuthorizedAtUtc = null;
            mapping.LiveScreenAuthorizedAssignmentUtc = null;
            mapping.LiveScreenPolicyVersion = null;
            await _db.SaveChangesAsync(ct);
        }
        _readiness.Clear(employee.DeviceId);
        var stopped = _sessions.StopDeviceSession(
            sessionId,
            employee.DeviceId,
            employee.EmployeeId);

        if (!stopped)
            return NotFound();

        _mediaAuthorization.RevokeSession(sessionId);

        return NoContent();
    }

    private int? GetEmployeeId()
    {
        var value = User.FindFirst("employee_id")?.Value;

        return int.TryParse(value, out var id) && id > 0
            ? id
            : null;
    }
}