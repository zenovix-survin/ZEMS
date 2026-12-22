namespace Biometric.AgentService.Services;

/// <summary>
/// Thread-safe in-memory handoff between SignalR (LiveScreenConnectionService)
/// and the local named pipe (AgentPipeServer) so ClientAgent wakes immediately
/// when an admin clicks Start Streaming or Stop Streaming.
/// </summary>
public sealed class LiveScreenSignalQueue
{
    private readonly object _sync = new();
    private long _sequence;
    private string _event = "none";
    private Guid? _sessionId;
    private DateTime? _expiresAtUtc;

    public void RecordStart(Guid sessionId, DateTime expiresAtUtc)
    {
        lock (_sync)
        {
            _sequence++;
            _event = "start";
            _sessionId = sessionId;
            _expiresAtUtc = expiresAtUtc.ToUniversalTime();
        }
    }

    public void RecordStop(Guid sessionId)
    {
        lock (_sync)
        {
            _sequence++;
            _event = "stop";
            _sessionId = sessionId;
            _expiresAtUtc = null;
        }
    }

    public SignalSnapshot Read()
    {
        lock (_sync)
        {
            return new SignalSnapshot(_sequence, _event, _sessionId, _expiresAtUtc);
        }
    }

    public sealed record SignalSnapshot(long Sequence, string Event, Guid? SessionId, DateTime? ExpiresAtUtc);
}
