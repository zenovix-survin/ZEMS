using Microsoft.Extensions.Logging;
using System.Drawing;
using System.Net;
using System.Net.Http.Json;
using System.Reflection.Emit;
using Label = System.Windows.Forms.Label;

namespace Biometric.ClientAgent.Services;
//This service will deliver pending requests to the interactive Windows desktop, display the request visibly and allow it to be ended locally.This is a request-delivery service, not the video capture service.
internal sealed class LiveScreenRequestMonitor : IDisposable
{
    private readonly HttpClient _http;
    private readonly ILogger _logger;
    private readonly CancellationToken _ct;

    private readonly System.Windows.Forms.Timer _timer;

    private Form? _window;
    private System.Windows.Forms.Label? _statusLabel;

    private Guid? _sessionId;

    private bool _busy;
    private bool _disposed;
    private bool _connectionFailed;

    public LiveScreenRequestMonitor(
        HttpClient http,
        ILogger logger,
        CancellationToken ct)
    {
        _http = http;
        _logger = logger;
        _ct = ct;

        _timer = new System.Windows.Forms.Timer
        {
            Interval = 3000
        };

        _timer.Tick += OnTick;
    }

    public void Start()
    {
        _timer.Start();

        _logger.LogInformation(
            "LiveScreenRequestMonitor started.");
    }

    private async void OnTick(
        object? sender,
        EventArgs e)
    {
        if (_busy || _disposed || _ct.IsCancellationRequested)
            return;

        _busy = true;

        try
        {
            using var response = await _http.PostAsJsonAsync(
                "/api/live-screen/device/pending",
                new { Poll = true },
                _ct);

            if (_disposed)
                return;

            if (response.StatusCode == HttpStatusCode.NoContent)
            {
                ClearRequest();
                _connectionFailed = false;
                return;
            }

            response.EnsureSuccessStatusCode();

            var request = await response.Content
                .ReadFromJsonAsync<PendingRequest>(
                    cancellationToken: _ct);

            if (_disposed)
                return;

            if (request == null ||
                request.ExpiresAtUtc.ToUniversalTime() <= DateTime.UtcNow)
            {
                ClearRequest();
                return;
            }

            _connectionFailed = false;

            if (_sessionId != request.SessionId)
            {
                ClearRequest();

                _sessionId = request.SessionId;

                _logger.LogInformation(
                    "Live viewing request delivered to interactive desktop. Session={SessionId}",
                    request.SessionId);

                ShowRequestWindow();
            }

            if (_statusLabel != null)
            {
                _statusLabel.Text =
                    "An administrator has requested live screen viewing.\n\n" +
                    "No video is currently being captured.";
            }
        }
        catch (OperationCanceledException)
            when (_ct.IsCancellationRequested)
        {
            // Normal application shutdown.
        }
        catch (Exception ex)
        {
            if (!_connectionFailed)
            {
                _logger.LogWarning(
                    "Live screen request polling failed. ErrorType={ErrorType}",
                    ex.GetType().Name);

                _connectionFailed = true;
            }

            if (!_disposed && _statusLabel != null)
            {
                _statusLabel.Text =
                    "Connection unavailable.\n" +
                    "No video is being captured.";
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private void ShowRequestWindow()
    {
        _window = new Form
        {
            Text = "ZEMS Live Screen Sharing",
            Size = new Size(390, 200),
            StartPosition = FormStartPosition.CenterScreen,
            FormBorderStyle = FormBorderStyle.FixedDialog,
            MaximizeBox = false,
            MinimizeBox = false,
            ControlBox = false,
            TopMost = true,
            ShowInTaskbar = true
        };

        _statusLabel = new Label
        {
            Dock = DockStyle.Fill,
            Padding = new Padding(16),
            TextAlign = ContentAlignment.MiddleCenter,
            Text = "Live viewing requested.\nNo video is being captured."
        };

        var stopButton = new Button
        {
            Text = "End sharing request",
            Dock = DockStyle.Bottom,
            Height = 40
        };

        stopButton.Click += async (_, _) =>
            await StopRequestAsync();

        _window.Controls.Add(_statusLabel);
        _window.Controls.Add(stopButton);

        _window.Show();
    }

    private async Task StopRequestAsync()
    {
        if (_busy || _sessionId == null || _disposed)
            return;

        _busy = true;

        try
        {
            using var response = await _http.PostAsJsonAsync(
                "/api/live-screen/device/stop",
                new { SessionId = _sessionId.Value },
                _ct);

            if (_disposed)
                return;

            if (response.IsSuccessStatusCode ||
                response.StatusCode == HttpStatusCode.NotFound)
            {
                ClearRequest();
                return;
            }

            response.EnsureSuccessStatusCode();
        }
        catch (OperationCanceledException)
            when (_ct.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "Could not end live viewing request. ErrorType={ErrorType}",
                ex.GetType().Name);

            if (!_disposed && _statusLabel != null)
            {
                _statusLabel.Text =
                    "Could not contact the server. Please retry.";
            }
        }
        finally
        {
            _busy = false;
        }
    }

    private void ClearRequest()
    {
        _sessionId = null;

        if (_window != null)
        {
            _window.Close();
            _window.Dispose();
            _window = null;
        }

        _statusLabel = null;
    }

    public void Dispose()
    {
        if (_disposed)
            return;

        _disposed = true;

        _timer.Stop();
        _timer.Dispose();

        ClearRequest();
    }

    private sealed record PendingRequest(
        Guid SessionId,
        int EmployeeId,
        int MonitorIndex,
        int FramesPerSecond,
        DateTime ExpiresAtUtc);
}