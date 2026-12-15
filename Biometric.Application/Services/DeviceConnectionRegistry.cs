using System.Collections.Concurrent;

namespace BiometricSystem.Biometric.Api.Services;

public sealed class DeviceConnectionRegistry
{
    private readonly ConcurrentDictionary<int, DeviceConnection>
        _connections = new();

    public void Register(int deviceId, string connectionId)
    {
        _connections[deviceId] = new DeviceConnection(deviceId,connectionId,DateTime.UtcNow);
    }

    public bool IsConnected(int deviceId)
    {
        return _connections.ContainsKey(deviceId);
    }

    public DeviceConnection? GetConnection(int deviceId)
    {
        return _connections.TryGetValue(deviceId, out var connection)
            ? connection
            : null;
    }

    public void Unregister(int deviceId, string connectionId)
    {
        if (_connections.TryGetValue(
                deviceId, out var current) &&
            current.ConnectionId == connectionId)
        {
            _connections.TryRemove(
                new KeyValuePair<int, DeviceConnection>(deviceId, current));
        }
    }

    public IReadOnlyList<DeviceConnection>
        GetConnectedDevices()
    {
        return _connections.Values.ToList();
    }
}

public sealed record DeviceConnection(int DeviceId,string ConnectionId,DateTime ConnectedAtUtc);

//This registry tracks actual real-time connections rather than relying exclusively on heartbeat timestamps.
//Only a successfully authenticated device should be registered.