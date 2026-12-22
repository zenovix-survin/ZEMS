using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using Microsoft.EntityFrameworkCore;
using BiometricSystem.Biometric.Api.Configuration;
using Microsoft.Extensions.Options;
using static BiometricSystem.Biometric.Application.DTOs.LiveScreenDto;

namespace BiometricSystem.Biometric.Api.Services;

public sealed class LiveScreenAvailabilityService
{
    private readonly AppDbContext _context;

    private static readonly TimeSpan HeartbeatTimeout =
        TimeSpan.FromSeconds(150);

    private readonly DeviceConnectionRegistry _connections;

    private readonly LiveScreenReadiness _readiness;
    private readonly LiveScreenOptions _options;

    public LiveScreenAvailabilityService(AppDbContext context, DeviceConnectionRegistry connections, LiveScreenReadiness readiness, IOptions<LiveScreenOptions> options)
    {
        _context = context;
        _connections = connections;
        _readiness = readiness;
        _options = options.Value;
    }

    public async Task<List<LiveScreenEmployeeDto>>
        GetEmployeesAsync(CancellationToken ct)
    {
        var cutoff = DateTime.UtcNow.Subtract(
            HeartbeatTimeout);

        var mappings = await _context
            .EmployeeComputerMappings
            .AsNoTracking()
            .Where(x =>
                x.IsActive &&
                x.Employee != null &&
                x.Employee.IsActive &&
                x.ComputerDevice != null &&
                x.ComputerDevice.IsActive)
            .Select(x => new LiveScreenEmployeeDto
            {
                EmployeeId = x.EmployeeId,
                MappingId = x.Id,
                SharingAuthorized = x.LiveScreenAuthorizedAtUtc != null && x.LiveScreenAuthorizedAssignmentUtc == x.AssignedAtUtc && x.LiveScreenPolicyVersion == _options.PolicyVersion,

                EmployeeName = 
                    x.Employee!.FullName,

                DeviceId = x.ComputerDeviceId,

                MachineName =
                    x.ComputerDevice!.MachineName,

                IsDeviceOnline =
                    x.ComputerDevice.LastHeartbeatUtc != null &&
                    x.ComputerDevice.LastHeartbeatUtc >= cutoff,

                IsClientAgentOnline =
                    x.ComputerDevice.LastClientHeartbeatUtc != null &&
                    x.ComputerDevice.LastClientHeartbeatUtc >= cutoff,

                // Heartbeats alone do not establish permission
                // or readiness for live screen sharing.
                IsLiveViewAvailable = false
            })
            .OrderBy(x => x.EmployeeName)
            .ToListAsync(ct);

        foreach (var employee in mappings)
        {
            employee.IsDeviceConnected =
                _connections.IsConnected(
                    employee.DeviceId);
            employee.IsLocked = _readiness.IsLocked(employee.DeviceId);
            employee.Monitors = _readiness.GetMonitors(employee.DeviceId).ToList();
            employee.IsLiveViewAvailable = _options.Enabled && employee.SharingAuthorized && employee.IsDeviceOnline && employee.IsClientAgentOnline && employee.IsDeviceConnected && !employee.IsLocked && _readiness.IsReady(employee.DeviceId, employee.EmployeeId, employee.MappingId);
        }

        return mappings;
    }

    public async Task<LiveScreenEmployeeDto?>
        GetEmployeeAsync(int employeeId,CancellationToken ct)
    {
        var employees = await GetEmployeesAsync(ct);

        var matches = employees
            .Where(x => x.EmployeeId == employeeId)
            .Take(2)
            .ToList();

        return matches.Count == 1
            ? matches[0]
            : null;
    }
}