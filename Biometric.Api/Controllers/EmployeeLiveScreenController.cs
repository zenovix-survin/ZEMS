using BiometricSystem.Biometric.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BiometricSystem.Biometric.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/employee/live-screen")]
public sealed class EmployeeLiveScreenController : ControllerBase
{
    private readonly LiveScreenAvailabilityService _availability;

    private readonly LiveScreenSessionRegistry _sessions;

    private readonly MediaAuthorizationService _mediaAuthorization;

    public EmployeeLiveScreenController(
        LiveScreenAvailabilityService availability,
        LiveScreenSessionRegistry sessions,
        MediaAuthorizationService mediaAuthorization)
    {
        _availability = availability;
        _sessions = sessions;
        _mediaAuthorization = mediaAuthorization;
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

        var session = _sessions.GetDevicePendingRequest(
            employee.DeviceId,
            employee.EmployeeId);

        return Ok(new
        {
            employee.EmployeeId,
            employee.MachineName,
            deviceConnected = employee.IsDeviceConnected,
            clientAgentOnline = employee.IsClientAgentOnline,

            status = session != null
                ? "Requested"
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

        var pending = _sessions.GetDevicePendingRequest(
            employee.DeviceId,
            employee.EmployeeId);

        if (pending?.SessionId != sessionId)
            return NotFound();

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