using System.Collections.Concurrent;
using BiometricSystem.Biometric.Api.Configuration;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.Extensions.Options;

namespace BiometricSystem.Biometric.Api.Services;

public sealed class LiveScreenReadiness(DeviceConnectionRegistry connections, IOptions<LiveScreenOptions> options)
{
    private sealed record Lease(int EmployeeId, int MappingId, string ConnectionId, DateTime ExpiresUtc);
    private readonly ConcurrentDictionary<int, Lease> _ready = new();

    public bool Authorized(EmployeeComputerMapping m) =>
        options.Value.Enabled && m.IsActive &&
        m.LiveScreenAuthorizedAtUtc != null &&
        m.LiveScreenAuthorizedAssignmentUtc == m.AssignedAtUtc &&
        m.LiveScreenPolicyVersion == options.Value.PolicyVersion;

    public bool IsReady(int deviceId, int employeeId, int mappingId)
    {
        var c = connections.GetConnection(deviceId);
        return c != null && _ready.TryGetValue(deviceId, out var lease) &&
            lease.EmployeeId == employeeId && lease.MappingId == mappingId &&
            lease.ConnectionId == c.ConnectionId && lease.ExpiresUtc > DateTime.UtcNow;
    }

    public void Renew(EmployeeComputerMapping m)
    {
        var c = connections.GetConnection(m.ComputerDeviceId);
        if (c == null || !Authorized(m)) { Clear(m.ComputerDeviceId); return; }
        _ready[m.ComputerDeviceId] = new Lease(m.EmployeeId, m.Id, c.ConnectionId, DateTime.UtcNow.AddSeconds(10));
    }

    public void Clear(int deviceId) => _ready.TryRemove(deviceId, out _);
}
