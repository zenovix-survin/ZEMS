using BiometricSystem.Biometric.Api.Configuration;
using BiometricSystem.Biometric.Application.DTOs;
using Microsoft.Extensions.Options;
using static BiometricSystem.Biometric.Application.DTOs.LiveScreenDto;

namespace BiometricSystem.Biometric.Api.Services;

public sealed class LiveScreenSessionRegistry
{
    private readonly object _sync = new();

    private readonly Dictionary<Guid, LiveScreenSessionDto>
        _sessions = new();

    private readonly LiveScreenOptions _options;
    private readonly ILogger<LiveScreenSessionRegistry> _logger;

    public LiveScreenSessionRegistry(
        IOptions<LiveScreenOptions> options,
        ILogger<LiveScreenSessionRegistry> logger)
    {
        _options = options.Value;
        _logger = logger;
    }

    public LiveScreenSessionDto CreateRequest(
        int employeeId,
        int deviceId,
        string administratorId,
        int monitorIndex,
        int framesPerSecond)
    {
        lock (_sync)
        {
            RemoveExpiredSessions();

            if (_sessions.Values.Any(x => x.DeviceId == deviceId))
            {
                throw new InvalidOperationException(
                    "This device already has a live viewing session.");
            }

            if (_sessions.Values.Any(x =>
                    x.AdministratorId == administratorId))
            {
                throw new InvalidOperationException(
                    "Administrator already has a viewing session.");
            }

            if (_sessions.Count >=
                _options.MaxConcurrentViewers)
            {
                throw new InvalidOperationException(
                    "Maximum concurrent viewers reached.");
            }

            var activeDevices = _sessions.Values
                .Select(x => x.DeviceId)
                .Distinct()
                .ToHashSet();

            if (!activeDevices.Contains(deviceId) &&
                activeDevices.Count >=
                    _options.MaxConcurrentStreams)
            {
                throw new InvalidOperationException(
                    "Maximum concurrent streams reached.");
            }

            var now = DateTime.UtcNow;

            var session = new LiveScreenSessionDto
            {
                SessionId = Guid.NewGuid(),
                EmployeeId = employeeId,
                DeviceId = deviceId,
                AdministratorId = administratorId,
                MonitorIndex = monitorIndex,

                FramesPerSecond = Math.Clamp(
                    framesPerSecond,
                    1,
                    Math.Max(1, _options.MaxFramesPerSecond)),

                Status = LiveScreenSessionStatus.Requested,

                CreatedAtUtc = now,

                ExpiresAtUtc = now.AddMinutes(
                    _options.SessionDurationMinutes)
            };

            _sessions.Add(session.SessionId, session);

            _logger.LogInformation(
                "Live viewing requested. Session={SessionId}, " +
                "Admin={AdminId}, Employee={EmployeeId}, Device={DeviceId}",
                session.SessionId,
                administratorId,
                employeeId,
                deviceId);

            return Clone(session);
        }
    }

    public IReadOnlyList<LiveScreenSessionDto> GetActiveSessions(
        string administratorId)
    {
        lock (_sync)
        {
            RemoveExpiredSessions();

            return _sessions.Values
                .Where(x => x.AdministratorId == administratorId)
                .Select(Clone)
                .ToList();
        }
    }

    public LiveScreenSessionDto? GetSession(
        Guid sessionId,
        string administratorId)
    {
        lock (_sync)
        {
            RemoveExpiredSessions();

            if (!_sessions.TryGetValue(
                    sessionId, out var session))
                return null;

            if (session.AdministratorId != administratorId)
                return null;

            return Clone(session);
        }
    }

    public bool StopSession(
        Guid sessionId,
        string administratorId)
    {
        lock (_sync)
        {
            if (!_sessions.TryGetValue(
                    sessionId, out var session))
                return false;

            if (session.AdministratorId != administratorId)
                return false;

            EndSession(
                session,
                LiveScreenSessionStatus.Stopped);

            return true;
        }
    }

    public void RemoveExpiredSessions()
    {
        lock (_sync)
        {
            var now = DateTime.UtcNow;

            var expired = _sessions.Values
                .Where(x => x.ExpiresAtUtc <= now)
                .ToList();

            foreach (var session in expired)
            {
                EndSession(
                    session,
                    LiveScreenSessionStatus.Expired);
            }
        }
    }

    private void EndSession(LiveScreenSessionDto session,LiveScreenSessionStatus status)
    {
        session.Status = status;
        session.EndedAtUtc = DateTime.UtcNow;

        _sessions.Remove(session.SessionId);

        _logger.LogInformation(
            "Live viewing request ended. " +
            "Session={SessionId}, Admin={AdminId}, " +
            "Employee={EmployeeId}, Status={Status}",
            session.SessionId,
            session.AdministratorId,
            session.EmployeeId,
            status);
    }

    private static LiveScreenSessionDto Clone(LiveScreenSessionDto source)
    {
        return new LiveScreenSessionDto
        {
            SessionId = source.SessionId,
            EmployeeId = source.EmployeeId,
            DeviceId = source.DeviceId,
            AdministratorId = source.AdministratorId,
            MonitorIndex = source.MonitorIndex,
            FramesPerSecond = source.FramesPerSecond,
            Status = source.Status,
            CreatedAtUtc = source.CreatedAtUtc,
            ExpiresAtUtc = source.ExpiresAtUtc,
            EndedAtUtc = source.EndedAtUtc
        };
    }

    public IReadOnlyList<LiveScreenSessionDto> Snapshot()
    {
        lock (_sync) { RemoveExpiredSessions(); return _sessions.Values.Select(Clone).ToList(); }
    }

    public LiveScreenSessionDto? GetDeviceSession(int deviceId, int employeeId)
    {
        lock (_sync)
        {
            RemoveExpiredSessions();
            var session = _sessions.Values.FirstOrDefault(x => x.DeviceId == deviceId && x.EmployeeId == employeeId);
            return session == null ? null : Clone(session);
        }
    }

    public LiveScreenSessionDto? BeginPublishing(Guid id, int deviceId, int employeeId)
    {
        lock (_sync)
        {
            RemoveExpiredSessions();
            if (!_sessions.TryGetValue(id, out var s) || s.DeviceId != deviceId ||
                s.EmployeeId != employeeId || s.Status != LiveScreenSessionStatus.Requested)
                return null;
            s.Status = LiveScreenSessionStatus.Connecting;
            return Clone(s);
        }
    }

    public void MarkMediaActive(Guid id)
    {
        lock (_sync)
        {
            RemoveExpiredSessions();
            if (_sessions.TryGetValue(id, out var s) && s.Status == LiveScreenSessionStatus.Connecting)
                s.Status = LiveScreenSessionStatus.Active;
        }
    }

    public LiveScreenSessionDto? GetDevicePendingRequest(int deviceId,int employeeId)
    {
        lock (_sync)
        {
            RemoveExpiredSessions();

            var session = _sessions.Values
                .FirstOrDefault(x =>
                    x.DeviceId == deviceId &&
                    x.EmployeeId == employeeId &&
                    x.Status == LiveScreenSessionStatus.Requested);

            return session == null
                ? null
                : Clone(session);
        }
    }

    public bool StopDeviceSession(Guid sessionId,int deviceId,int employeeId)
    {
        lock (_sync)
        {
            RemoveExpiredSessions();

            if (!_sessions.TryGetValue(sessionId, out var session))
                return false;

            if (session.DeviceId != deviceId ||
                session.EmployeeId != employeeId)
            {
                return false;
            }

            EndSession(
                session,
                LiveScreenSessionStatus.Stopped);

            return true;
        }
    }
}