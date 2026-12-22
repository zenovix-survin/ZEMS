using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Net.Http.Json;

namespace Biometric.ClientAgent.Services;

/// <summary>
/// Admin-consented, popup-free live screen monitor.
/// Enumerates displays via DXGI, reports readiness to the backend when the Windows
/// session is active & unlocked, and starts/stops DXGI capture automatically.
/// Auto-terminates on session lock, logoff, disconnect, revocation, or expiry.
/// </summary>
internal sealed class LiveScreenRequestMonitor : IDisposable
{
    private readonly HttpClient _http;
    private readonly ILogger _logger;
    private readonly CancellationToken _appToken;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 2000 };
    private readonly System.Windows.Forms.Timer _signalTimer = new() { Interval = 350 };
    private readonly Action<string>? _onStatusChanged;

    private CancellationTokenSource? _captureCts;
    private Task? _captureTask;
    private Guid? _session;
    private Guid? _lastFinished;
    private long _lastSignalSequence;
    private bool _signalBusy;
    private bool _authorized;
    private bool _locked;
    private bool _busy;
    private bool _disposed;
    private bool _mediaActive;
    private int _generation;
    private DateTime? _authorizationRevision;
    private IReadOnlyList<DxgiDisplayInfo> _monitors = [];
    private string _currentStatusText = "Live monitoring: Idle";

    public LiveScreenRequestMonitor(
        HttpClient http,
        ILogger logger,
        CancellationToken ct,
        Action<string>? onStatusChanged = null)
    {
        _http = http;
        _logger = logger;
        _appToken = ct;
        _onStatusChanged = onStatusChanged;
        _timer.Tick += Poll;
        _signalTimer.Tick += PollSignal;
    }

    public void Start()
    {
        RefreshMonitors();
        SystemEvents.SessionSwitch += SessionChanged;
        SystemEvents.SessionEnding += SessionEnding;
        SystemEvents.DisplaySettingsChanged += DisplaySettingsChanged;
        _timer.Start();
        _signalTimer.Start();
        UpdateStatus();
        _logger.LogInformation("LiveScreenRequestMonitor started (DXGI popup-free mode; {Count} displays).", _monitors.Count);
    }

    private async void PollSignal(object? sender, EventArgs e)
    {
        if (_disposed || _signalBusy || _appToken.IsCancellationRequested) return;
        _signalBusy = true;
        try
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_appToken);
            timeout.CancelAfter(TimeSpan.FromMilliseconds(500));
            using var response = await _http.PostAsJsonAsync("/local/live-screen/signal", new { }, timeout.Token);
            if (!response.IsSuccessStatusCode) return;
            var signal = await response.Content.ReadFromJsonAsync<SignalSnapshot>(cancellationToken: timeout.Token);
            if (signal == null || signal.Sequence <= _lastSignalSequence) return;
            _lastSignalSequence = signal.Sequence;

            if (string.Equals(signal.Event, "stop", StringComparison.OrdinalIgnoreCase))
            {
                if (_session != null && (signal.SessionId == null || signal.SessionId == _session))
                {
                    _logger.LogInformation("Instant SignalR stop received; ending DXGI stream.");
                    EndCapture(reportStop: false);
                    UpdateStatus();
                }
            }
            else if (string.Equals(signal.Event, "start", StringComparison.OrdinalIgnoreCase))
            {
                _logger.LogInformation("Instant SignalR start received; waking poll immediately.");
                if (!_busy) Poll(null, EventArgs.Empty);
            }
        }
        catch { /* Fallback 2s poll continues normally if AgentService signal endpoint is unavailable. */ }
        finally { _signalBusy = false; }
    }

    private void RefreshMonitors()
    {
        try
        {
            _monitors = DxgiDisplayEnumerator.Enumerate();
        }
        catch (Exception ex)
        {
            _logger.LogWarning("DXGI display enumeration failed: {ErrorType}", ex.GetType().Name);
            _monitors = [];
        }
    }

    private void DisplaySettingsChanged(object? sender, EventArgs e)
    {
        if (_disposed) return;
        RefreshMonitors();
        if (_session != null)
        {
            _logger.LogInformation("Display settings changed during active session; terminating stream cleanly.");
            EndCapture(reportStop: true);
        }
        UpdateStatus();
    }

    private void SessionChanged(object sender, SessionSwitchEventArgs args)
    {
        if (_disposed) return;

        switch (args.Reason)
        {
            case SessionSwitchReason.SessionLock:
            case SessionSwitchReason.SessionLogoff:
            case SessionSwitchReason.RemoteDisconnect:
            case SessionSwitchReason.ConsoleDisconnect:
                _locked = true;
                _logger.LogInformation("Session event {Reason}; stopping live screen stream.", args.Reason);
                EndCapture(reportStop: true);
                UpdateStatus();
                break;

            case SessionSwitchReason.SessionUnlock:
            case SessionSwitchReason.SessionLogon:
            case SessionSwitchReason.RemoteConnect:
            case SessionSwitchReason.ConsoleConnect:
                _locked = false;
                RefreshMonitors();
                UpdateStatus();
                break;
        }
    }

    private void SessionEnding(object sender, SessionEndingEventArgs args)
    {
        if (_disposed) return;
        _locked = true;
        EndCapture(reportStop: true);
    }

    private async void Poll(object? sender, EventArgs e)
    {
        if (_disposed || _busy || _appToken.IsCancellationRequested) return;
        _busy = true;
        try
        {
            if (_captureTask?.IsCompleted == true)
            {
                var finished = _session;
                EndCapture(reportStop: finished != null);
                if (finished != null) _lastFinished = finished;
            }

            if (_monitors.Count == 0 && !_locked)
                RefreshMonitors();

            var generation = _generation;
            bool ready = !_locked && _monitors.Count > 0;
            var monitorPayload = _monitors
                .Select(m => new MonitorPayload(m.MonitorIndex, m.Name, m.Width, m.Height, m.IsPrimary))
                .ToList();

            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_appToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var response = await _http.PostAsJsonAsync(
                "/api/live-screen/device/pending",
                new
                {
                    Ready = ready,
                    AuthorizationRevision = _authorizationRevision,
                    Locked = _locked,
                    Monitors = monitorPayload
                },
                timeout.Token);

            response.EnsureSuccessStatusCode();
            var state = await response.Content.ReadFromJsonAsync<PollResponse>(cancellationToken: timeout.Token);
            if (_disposed || generation != _generation) return;

            var previousRevision = _authorizationRevision;
            _authorized = state?.Authorized == true;
            _authorizationRevision = state?.AuthorizationRevision;

            if (!_authorized || (previousRevision != null && previousRevision != _authorizationRevision))
            {
                EndCapture(reportStop: _session != null);
                UpdateStatus();
                return;
            }

            var request = state?.Session;
            if (request == null || request.ExpiresAtUtc.ToUniversalTime() <= DateTime.UtcNow)
            {
                EndCapture(reportStop: false);
                UpdateStatus();
                return;
            }

            if (!ready)
            {
                EndCapture(reportStop: true);
                UpdateStatus();
                return;
            }

            if (_session == request.SessionId)
            {
                _mediaActive = request.Status == 2;
                UpdateStatus();
                return;
            }

            if (_captureTask != null || request.Status != 0 || _lastFinished == request.SessionId)
            {
                EndCapture(reportStop: _session != null);
                UpdateStatus();
                return;
            }

            var remaining = request.ExpiresAtUtc.ToUniversalTime() - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero)
            {
                UpdateStatus();
                return;
            }

            var target = DxgiDisplayEnumerator.ResolveTarget(request.MonitorIndex);
            _session = request.SessionId;
            _lastFinished = request.SessionId;
            _captureCts = CancellationTokenSource.CreateLinkedTokenSource(_appToken);
            _captureCts.CancelAfter(remaining);
            var token = _captureCts.Token;
            UpdateStatus();

            using var publishTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            publishTimeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var grantResponse = await _http.PostAsJsonAsync(
                "/api/live-screen/device/publish",
                new { request.SessionId },
                publishTimeout.Token);
            grantResponse.EnsureSuccessStatusCode();
            var grant = await grantResponse.Content.ReadFromJsonAsync<Grant>(cancellationToken: publishTimeout.Token)
                ?? throw new InvalidOperationException("Media grant missing.");

            if (_disposed || generation != _generation || token.IsCancellationRequested || _locked)
            {
                EndCapture(reportStop: true);
                return;
            }

            _captureTask = Task.Run(async () =>
            {
                try
                {
                    await LiveScreenPublisher.PublishAsync(target, grant.Url, grant.Token, request.FramesPerSecond, token);
                }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (Exception ex)
                {
                    _logger.LogWarning("Live DXGI publisher stopped: {ErrorType} - {Message}", ex.GetType().Name, ex.Message);
                }
            }, CancellationToken.None);
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Live screen control unavailable: {ErrorType}", ex.GetType().Name);
            _authorized = false;
            EndCapture(reportStop: _session != null);
        }
        finally
        {
            _busy = false;
            UpdateStatus();
        }
    }

    private void EndCapture(bool reportStop)
    {
        _generation++;
        var previous = _session;
        var cts = _captureCts;
        var task = _captureTask;

        _captureCts = null;
        _captureTask = null;
        _session = null;
        _mediaActive = false;

        if (cts != null)
        {
            cts.Cancel();
            if (task != null)
                _ = task.ContinueWith(_ => cts.Dispose(), TaskScheduler.Default);
            else
                cts.Dispose();
        }

        if (reportStop && previous != null && !_disposed)
            _ = ReportStopAsync(previous.Value);
    }

    private async Task ReportStopAsync(Guid session)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            using var response = await _http.PostAsJsonAsync(
                "/api/live-screen/device/stop",
                new { SessionId = session },
                timeout.Token);
        }
        catch { /* local capture is already stopped; readiness lease expires server-side */ }
    }

    private void UpdateStatus()
    {
        var next = _locked
            ? "Live monitoring: Paused (session locked)"
            : !_authorized
                ? "Live monitoring: Disabled by policy"
                : _session == null
                    ? $"Live monitoring: Ready ({_monitors.Count} display{(_monitors.Count == 1 ? "" : "s")})"
                    : _mediaActive
                        ? "Live monitoring: Active"
                        : "Live monitoring: Connecting...";

        if (next != _currentStatusText)
        {
            _currentStatusText = next;
            _onStatusChanged?.Invoke(next);
        }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.SessionSwitch -= SessionChanged;
        SystemEvents.SessionEnding -= SessionEnding;
        SystemEvents.DisplaySettingsChanged -= DisplaySettingsChanged;
        _timer.Stop();
        _timer.Dispose();
        _signalTimer.Stop();
        _signalTimer.Dispose();
        EndCapture(reportStop: false);
    }

    private sealed record SignalSnapshot(long Sequence, string Event, Guid? SessionId, DateTime? ExpiresAtUtc);
    private sealed record MonitorPayload(int MonitorIndex, string Name, int Width, int Height, bool IsPrimary);
    private sealed record PollResponse(bool Authorized, DateTime? AuthorizationRevision, PendingSession? Session);
    private sealed record PendingSession(Guid SessionId, int MonitorIndex, int FramesPerSecond, int Status, DateTime ExpiresAtUtc);
    private sealed record Grant(string Url, string Token, DateTime ExpiresAtUtc);
}
