
using BiometricSystem.Biometric.Api.Configuration;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.Extensions.Options;
using System.Security.Cryptography;
using System.Text;
using static BiometricSystem.Biometric.Application.DTOs.LiveScreenDto;
using static System.Collections.Specialized.BitVector32;

namespace BiometricSystem.Biometric.Api.Services;

public sealed class MediaAuthorizationService
{
    private readonly object _sync = new();

    private readonly Dictionary<string, StoredGrant>
        _grants = new();

    private readonly LiveScreenSessionRegistry _sessions;

    private readonly DeviceConnectionRegistry _connections;

    private readonly LiveScreenOptions _options;

    public MediaAuthorizationService(
        LiveScreenSessionRegistry sessions,
        DeviceConnectionRegistry connections,
        IOptions<LiveScreenOptions> options)
    {
        _sessions = sessions;
        _connections = connections;
        _options = options.Value;
    }

    private sealed class StoredGrant
    {
        public required Guid SessionId { get; init; }

        public required string AdministratorId { get; init; }

        public required int DeviceId { get; init; }

        public required string DeviceConnectionId { get; init; }

        public required string Path { get; init; }

        public required string Action { get; init; }

        public required DateTime ExpiresAtUtc { get; init; }

        public string? MediaConnectionId { get; set; }
    }

    internal MediaAccessGrantDto IssueGrant(
        Guid sessionId,
        string administratorId,
        string action)
    {
        if (!_options.Enabled)
        {
            throw new InvalidOperationException(
                "Live streaming is disabled.");
        }

        if (action is not ("publish" or "read"))
        {
            throw new ArgumentException(
                "Invalid media permission.");
        }

        var session = _sessions.GetSession(
            sessionId,
            administratorId)
            ?? throw new InvalidOperationException(
                "Viewing session does not exist.");

        if (!IsAllowedStatus(session.Status, action))
        {
            throw new InvalidOperationException(
                "Session is not authorized for media access.");
        }

        var connection =
            _connections.GetConnection(session.DeviceId)
            ?? throw new InvalidOperationException(
                "Employee device is disconnected.");

        var token = Convert.ToHexString(
            RandomNumberGenerator.GetBytes(32));

        var path = $"live/{session.SessionId:N}";

        var expiresAtUtc = session.ExpiresAtUtc;

        lock (_sync)
        {
            RemoveExpiredGrants();

            _grants.Add(HashToken(token), new StoredGrant
            {
                SessionId = session.SessionId,

                AdministratorId = administratorId,

                DeviceId = session.DeviceId,

                DeviceConnectionId = connection.ConnectionId,

                Path = path,

                Action = action,

                ExpiresAtUtc = expiresAtUtc
            });
        }

        return new MediaAccessGrantDto(
            token,
            path,
            action,
            expiresAtUtc);
    }

    public DateTime? Authorize(
        MediaAuthorizationRequestDto request)
    {
        if (!_options.Enabled)
        {
            return null;
        }

        if (request.Action is not ("publish" or "read") ||
            request.Protocol != "webrtc")
        {
            return null;
        }

        var token = request.Token;

        if (string.IsNullOrWhiteSpace(token))
        {
            token = request.Password;
        }

        if (string.IsNullOrWhiteSpace(token) ||
            token.Length != 64 ||
            string.IsNullOrWhiteSpace(request.Id))
        {
            return null;
        }

        lock (_sync)
        {
            RemoveExpiredGrants();

            if (!_grants.TryGetValue(
                    HashToken(token),
                    out var grant))
            {
                return null;
            }

            if (!string.Equals(
                    grant.Path,
                    request.Path,
                    StringComparison.Ordinal) ||
                grant.Action != request.Action)
            {
                return null;
            }

            var session = _sessions.GetSession(
                grant.SessionId,
                grant.AdministratorId);

            if (session == null ||
                !IsAllowedStatus(
                    session.Status,
                    grant.Action))
            {
                return null;
            }

            var connection =
                _connections.GetConnection(grant.DeviceId);

            if (connection == null ||
                connection.ConnectionId !=
                    grant.DeviceConnectionId)
            {
                return null;
            }

            if (grant.MediaConnectionId != null &&
                grant.MediaConnectionId != request.Id)
            {
                return null;
            }

            grant.MediaConnectionId = request.Id;

            return grant.ExpiresAtUtc;
        }
    }

    public Guid? GetBoundSession(string path, string action, string mediaId)
    {
        lock (_sync)
        {
            RemoveExpiredGrants();
            var grant = _grants.Values.FirstOrDefault(g => g.Path == path && g.Action == action &&
                g.MediaConnectionId == mediaId);
            if (grant == null) return null;
            var session = _sessions.GetSession(grant.SessionId, grant.AdministratorId);
            var device = _connections.GetConnection(grant.DeviceId);
            return session != null && device != null && device.ConnectionId == grant.DeviceConnectionId &&
                IsAllowedStatus(session.Status, action) ? grant.SessionId : null;
        }
    }

    public void RevokeSession(Guid sessionId)
    {
        lock (_sync)
        {
            var keys = _grants
                .Where(x => x.Value.SessionId == sessionId)
                .Select(x => x.Key)
                .ToList();

            foreach (var key in keys)
            {
                _grants.Remove(key);
            }
        }
    }

    private void RemoveExpiredGrants()
    {
        var now = DateTime.UtcNow;

        var keys = _grants
            .Where(x => x.Value.ExpiresAtUtc <= now)
            .Select(x => x.Key)
            .ToList();

        foreach (var key in keys)
        {
            _grants.Remove(key);
        }
    }

    private static bool IsAllowedStatus(
        LiveScreenSessionStatus status,
        string action)
    {
        return action switch
        {
            "publish" =>
                status is LiveScreenSessionStatus.Connecting
                    or LiveScreenSessionStatus.Active,

            "read" =>
                status == LiveScreenSessionStatus.Active,

            _ => false
        };
    }

    private static string HashToken(string token)
    {
        return Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(token)));
    }
}
//- Generates cryptographically random media access tokens.
//- Stores token hashes instead of raw tokens.
//- Separates publishing and viewing permissions.
//- Restricts credentials to a specific stream path.
//- Checks the existing viewing session.
//- Rejects expired grants.
//- Rejects disconnected or replaced device connections.
//- Rejects unauthorized streaming when live viewing is disabled.