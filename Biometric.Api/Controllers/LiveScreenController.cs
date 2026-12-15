using System.Security.Claims;
using BiometricSystem.Biometric.Api.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BiometricSystem.Biometric.Api.Controllers;

[ApiController]
[Authorize(Roles = "Admin")]
[Route("api/live-screen")]
public sealed class LiveScreenController : ControllerBase
{
    private readonly LiveScreenAvailabilityService _availability;
    private readonly LiveScreenSessionRegistry _sessions;
    private readonly DeviceConnectionRegistry _connections;

    public LiveScreenController(
        LiveScreenAvailabilityService availability,
        LiveScreenSessionRegistry sessions,
        DeviceConnectionRegistry connections)
    {
        _availability = availability;
        _sessions = sessions;
        _connections = connections;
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
    public IActionResult StopSession(Guid sessionId)
    {
        var adminId = GetAdministratorId();

        if (adminId == null)
            return Unauthorized();

        var stopped = _sessions.StopSession(
            sessionId, adminId);

        if (!stopped)
            return NotFound();

        return NoContent();
    }

    private string? GetAdministratorId()
    {
        return User.FindFirstValue(
            ClaimTypes.NameIdentifier);
    }
}