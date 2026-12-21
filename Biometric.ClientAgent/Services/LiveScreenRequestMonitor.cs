using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using System.Net.Http.Json;
using Windows.Graphics.Capture;

namespace Biometric.ClientAgent.Services;

internal sealed class LiveScreenRequestMonitor : IDisposable
{
    private bool _startupSetupShown;
    private readonly HttpClient _http;
    private readonly ILogger _logger;
    private readonly CancellationToken _appToken;
    private readonly System.Windows.Forms.Timer _timer = new() { Interval = 2000 };
    private readonly Form _controls = new()
    {
        Text = "ZEMS Screen Sharing",

        ClientSize = new Size(380, 160),

        FormBorderStyle = FormBorderStyle.FixedToolWindow,

        MaximizeBox = false,
        MinimizeBox = false,

        StartPosition = FormStartPosition.CenterScreen
    };
    private readonly Label _status = new() { Dock = DockStyle.Fill, Padding = new Padding(12) };
    private readonly Button _select = new() { Text = "Select work screen and allow viewing", Dock = DockStyle.Bottom, Height = 38 };
    private readonly Button _stop = new() { Text = "Stop and disable local sharing", Dock = DockStyle.Bottom, Height = 38 };
    private GraphicsCaptureItem? _selected;
    private CancellationTokenSource? _captureCts;
    private Task? _captureTask;
    private Guid? _session;
    private Guid? _lastFinished;
    private bool _authorized, _busy, _disposed, _selecting;
    private int _generation;
    private DateTime? _authorizationRevision;
    private DateTime? _selectedRevision;
    private bool _mediaActive;

    public LiveScreenRequestMonitor(HttpClient http, ILogger logger, CancellationToken ct)
    {
        _http = http; _logger = logger; _appToken = ct;
        _controls.Controls.Add(_status); _controls.Controls.Add(_select); _controls.Controls.Add(_stop);
        _controls.FormClosing += (_, e) =>
        {
            if (_disposed) return;
            e.Cancel = true;
            DisableLocal();
            _controls.Hide();
        };
        _select.Click += async (_, _) => await SelectSourceAsync();
        _stop.Click += (_, _) => DisableLocal();
        _timer.Tick += Poll;
        UpdateStatus();
    }

    public void Start()
    {
        SystemEvents.SessionSwitch += SessionChanged;
        _timer.Start();
        _logger.LogInformation("LiveScreenRequestMonitor started; no screen selected.");
    }

    public async void OpenControls()
    {
        if (_disposed) return;
        UpdateStatus();
        _controls.Show();
        _controls.Activate(); // Only in response to employee's local menu action.
        if (_authorized &&
       _selected == null &&
       !_selecting)
        {
            await SelectSourceAsync();
        }
    }

    private async Task SelectSourceAsync()
    {
        if (!_authorized || _selecting || _disposed) return;
        DisableLocal();
        _selecting = true;
        var generation = _generation;
        try
        {
            var item = await LiveScreenCaptureService.SelectAsync(_controls);
            if (item == null || _disposed || generation != _generation || !_authorized) return;
            _selected = item;
            _selectedRevision = _authorizationRevision;
            item.Closed += SourceClosed;
            _controls.TopMost = true;

            UpdateStatus();

            var area = Screen.FromControl(_controls).WorkingArea;

            _controls.Location = new Point(
                area.Right - _controls.Width - 15,
                area.Bottom - _controls.Height - 15
            );
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Screen selection failed: {ErrorType}", ex.GetType().Name);
            DisableLocal();
        }
        finally { _selecting = false; UpdateStatus(); }
    }

    private void SourceClosed(GraphicsCaptureItem sender, object args)
    {
        if (!_disposed && _controls.IsHandleCreated)
            try { _controls.BeginInvoke((Action)DisableLocal); } catch (InvalidOperationException) { }
    }

    private void SessionChanged(object sender, SessionSwitchEventArgs args)
    {
        if (args.Reason is not (SessionSwitchReason.SessionLock or SessionSwitchReason.SessionLogoff or
            SessionSwitchReason.RemoteDisconnect or SessionSwitchReason.ConsoleDisconnect)) return;
        if (_controls.IsHandleCreated && !_disposed)
            try { _controls.BeginInvoke((Action)DisableLocal); } catch (InvalidOperationException) { }
    }

    private async void Poll(object? sender, EventArgs e)
    {
        if (_disposed || _busy || _appToken.IsCancellationRequested) return;
        _busy = true;
        try
        {
            if (_captureTask?.IsCompleted == true)
            {
                // Do not silently restart after encoder failure or local capture ends.
                var finished = _session;
                DisableLocal();
                if (finished != null) _lastFinished = finished;
            }
            var generation = _generation;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_appToken);
            timeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var response = await _http.PostAsJsonAsync("/api/live-screen/device/pending",
                new { Ready = _selected != null && _controls.Visible, AuthorizationRevision = _selectedRevision }, timeout.Token);
            response.EnsureSuccessStatusCode();
            var state = await response.Content.ReadFromJsonAsync<PollResponse>(cancellationToken: timeout.Token);
            if (_disposed || generation != _generation) return;
            _authorized = state?.Authorized == true;
            _authorizationRevision = state?.AuthorizationRevision;
            if (_selected != null && _selectedRevision != _authorizationRevision) { DisableLocal(); return; }
            if (!_authorized) { DisableLocal(); return; }
            if (!_startupSetupShown &&
                _selected == null &&
               !_selecting)
            {
                _startupSetupShown = true;

                UpdateStatus();

                _controls.Show();
            }
            var request = state?.Session;
            if (request == null || request.ExpiresAtUtc.ToUniversalTime() <= DateTime.UtcNow)
            {
                EndCapture();
                UpdateStatus(); return;
            }
            if (_selected == null || !_controls.Visible) { DisableLocal(); return; }
            if (_session == request.SessionId) { _mediaActive = request.Status == 2; UpdateStatus(); return; }
            if (_captureTask != null || request.Status != 0 || _lastFinished == request.SessionId)
            {
                DisableLocal(); return;
            }
            // Set cancellation and the visible indicator before requesting any media credential.
            _session = request.SessionId;
            _lastFinished = request.SessionId;
            _captureCts = CancellationTokenSource.CreateLinkedTokenSource(_appToken);
            var remaining = request.ExpiresAtUtc.ToUniversalTime() - DateTime.UtcNow;
            if (remaining <= TimeSpan.Zero) { DisableLocal(); return; }
            _captureCts.CancelAfter(remaining);
            var token = _captureCts.Token;
            var source = _selected;
            UpdateStatus();
            using var publishTimeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            publishTimeout.CancelAfter(TimeSpan.FromSeconds(5));
            using var grantResponse = await _http.PostAsJsonAsync("/api/live-screen/device/publish",
                new { request.SessionId }, publishTimeout.Token);
            grantResponse.EnsureSuccessStatusCode();
            var grant = await grantResponse.Content.ReadFromJsonAsync<Grant>(cancellationToken: publishTimeout.Token)
                ?? throw new InvalidOperationException("Media grant missing.");
            if (_disposed || generation != _generation || token.IsCancellationRequested || !_controls.Visible) return;
            _captureTask = Task.Run(async () =>
            {
                try { await LiveScreenPublisher.PublishAsync(source, grant.Url, grant.Token, request.FramesPerSecond, token); }
                catch (OperationCanceledException) when (token.IsCancellationRequested) { }
                catch (Exception ex) { _logger.LogWarning("Live publisher stopped: {ErrorType}", ex.GetType().Name); }
            });
        }
        catch (Exception ex)
        {
            _logger.LogWarning("Live screen control unavailable: {ErrorType}", ex.GetType().Name);
            _authorized = false;
            DisableLocal();
        }
        finally { _busy = false; UpdateStatus(); }
    }

    private void EndCapture()
    {
        var cts = _captureCts;
        var task = _captureTask;
        _captureCts = null; _captureTask = null; _session = null; _mediaActive = false;
        if (cts == null) return;
        cts.Cancel();
        if (task != null) _ = task.ContinueWith(_ => cts.Dispose(), TaskScheduler.Default);
        else cts.Dispose();
    }

    private void DisableLocal()
    {
        _generation++;
        var previous = _session;
        EndCapture(); // local cancellation first; never wait for the API
        if (_selected != null) _selected.Closed -= SourceClosed;
        _selected = null; _selectedRevision = null;
        _controls.TopMost = false;
        if (previous != null && !_disposed) _ = ReportStopAsync(previous.Value);
        UpdateStatus();
    }

    private async Task ReportStopAsync(Guid session)
    {
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            using var response = await _http.PostAsJsonAsync("/api/live-screen/device/stop", new { SessionId = session }, timeout.Token);
        }
        catch { /* local capture is already stopped; readiness lease expires server-side */ }
    }

    private void UpdateStatus()
    {
        if (_disposed)
            return;

        _select.Enabled =
            _authorized &&
            !_selecting &&
            _selected == null;

        _select.Visible = _selected == null;

        _stop.Enabled =
            _selected != null ||
            _selecting;

        _controls.ClientSize = _selected == null
            ? new Size(380, 160)
            : new Size(340, 90);

        _status.Text = !_authorized
            ? "Authorize screen sharing in your employee portal."

            : _selected == null
                ? "Select your designated work display."

            : _session == null
                ? $"Ready: {_selected.DisplayName}\nNot streaming"

            : _mediaActive
                ? $"Live sharing: {_selected.DisplayName}"

            : $"Connecting: {_selected.DisplayName}";
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        SystemEvents.SessionSwitch -= SessionChanged;
        _timer.Stop(); _timer.Dispose();
        DisableLocal(); _controls.Dispose();
    }

    private sealed record PollResponse(bool Authorized, DateTime? AuthorizationRevision, PendingSession? Session);
    private sealed record PendingSession(Guid SessionId, int FramesPerSecond, int Status, DateTime ExpiresAtUtc);
    private sealed record Grant(string Url, string Token, DateTime ExpiresAtUtc);
}
