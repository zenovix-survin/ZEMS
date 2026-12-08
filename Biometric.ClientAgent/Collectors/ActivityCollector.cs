using Biometric.ClientAgent.Models;
using Biometric.ClientAgent.Native;
using Biometric.ClientAgent.Storage;
using Microsoft.Extensions.Logging;
using System.Diagnostics;
using System.Text;

namespace Biometric.ClientAgent.Collectors;

/// <summary>
/// Polls the foreground window on a fixed interval, accumulates observations
/// into completed activity intervals, and enqueues them for upload.
///
/// Design rules:
///  • Polling is fast (&lt;1ms) — just Win32 API calls and string comparisons.
///  • An interval is "completed" only when focus moves away OR the idle threshold is crossed.
///  • Each completed interval gets a stable ClientEventId for idempotent uploads.
///  • Intervals shorter than MinIntervalDurationSeconds are discarded.
/// </summary>
public sealed class ActivityCollector : IDisposable
{
    private readonly ClientAgentConfig _config;
    private readonly ActivityQueueStore _queue;
    private readonly ILogger<ActivityCollector> _logger;
    private readonly PeriodicTimer _pollTimer;

    private ActiveInterval? _current;
    private bool _disposed;

    private DateTime? _lastObservationUtc;
    private DateTime? _lastCompletedEndUtc;
    private uint _lastIdleMilliseconds;

    public ActivityCollector(
        ClientAgentConfig config,
        ActivityQueueStore sharedQueue,
        ILogger<ActivityCollector> logger)
    {
        _config = config;
        _queue = sharedQueue;
        _logger = logger;
        _pollTimer = new PeriodicTimer(
            TimeSpan.FromSeconds(config.ActivityPollIntervalSeconds));
    }

    /// <summary>Runs until cancellation is requested.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation(
            "ActivityCollector started. Poll={Poll}s IdleThreshold={Idle}s",
            _config.ActivityPollIntervalSeconds,
            _config.IdleThresholdSeconds);

        while (!ct.IsCancellationRequested && await _pollTimer.WaitForNextTickAsync(ct))
        {
            try
            {
                var observation = SampleForegroundWindow();
                ProcessObservation(observation);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "ActivityCollector: error sampling foreground window");
            }
        }

        // Flush the last open interval when shutting down.
        if (_current != null)
        {
            CloseCurrentInterval(_current.LastSeenAtUtc);
        }
        _logger.LogInformation("ActivityCollector stopped.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Sampling
    // ─────────────────────────────────────────────────────────────────────────

    private WindowObservation SampleForegroundWindow()
    {
        var idleMs = NativeMethods.GetIdleMilliseconds();
        _lastIdleMilliseconds = idleMs;
        var isIdle = idleMs >= (uint)(_config.IdleThresholdSeconds * 1000);

        if (isIdle)
        {
            return new WindowObservation
            {
                ProcessName = string.Empty,
                WindowTitle = string.Empty,
                IsIdle = true,
                ObservedAtUtc = DateTime.UtcNow
            };
        }

        var hWnd = NativeMethods.GetForegroundWindow();

        if (hWnd == IntPtr.Zero)
        {
            return new WindowObservation
            {
                ProcessName = string.Empty,
                WindowTitle = string.Empty,
                IsIdle = true,
                ObservedAtUtc = DateTime.UtcNow
            };
        }

        // Window title
        var titleBuf = new StringBuilder(512);
        NativeMethods.GetWindowText(hWnd, titleBuf, titleBuf.Capacity);
        var windowTitle = titleBuf.ToString();

        // Process name
        NativeMethods.GetWindowThreadProcessId(hWnd, out var pid);
        string processName;
        try
        {
            using var proc = Process.GetProcessById((int)pid);
            processName = proc.ProcessName; // e.g. "chrome", "devenv", "Code"
        }
        catch
        {
            processName = string.Empty;
        }

        // Use browser extension data only when it is recent and the foreground
        // process matches the browser that reported the active tab.
        string? websiteUrl = null;

        var browserProcess =
            string.Equals(
                processName,
                "chrome",
                StringComparison.OrdinalIgnoreCase)
            ||
            string.Equals(
                processName,
                "msedge",
                StringComparison.OrdinalIgnoreCase);

        if (browserProcess)
        {
            var browserState =
                BrowserActivityState.GetSnapshot(processName);

            var ageSeconds =
                (DateTime.UtcNow - browserState.ObservedAtUtc)
                .TotalSeconds;

            var stateIsFresh =
                browserState.ObservedAtUtc != default &&
                ageSeconds >= -5 &&
                ageSeconds <= 60;

            if (browserState.Focused && stateIsFresh)
            {
                websiteUrl = browserState.Url;

                if (!string.IsNullOrWhiteSpace(browserState.Title))
                {
                    windowTitle = browserState.Title;
                }
            }
        }

        return new WindowObservation
        {
            ProcessName = processName,
            WindowTitle = windowTitle,
            WebsiteUrl = websiteUrl,
            IsIdle = false,
            ObservedAtUtc = DateTime.UtcNow
        };
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Interval management
    // ─────────────────────────────────────────────────────────────────────────

    private void ProcessObservation(WindowObservation obs)
    {
        var now = obs.ObservedAtUtc;

        var maximumGapSeconds = Math.Max(
            10,
            _config.ActivityPollIntervalSeconds * 3);

        // Do not attribute unobserved time to the previous app.
        if (_lastObservationUtc.HasValue)
        {
            var gap =
                (now - _lastObservationUtc.Value).TotalSeconds;

            if (gap < 0 || gap > maximumGapSeconds)
            {
                if (_current != null)
                {
                    CloseCurrentInterval(
                        _current.LastSeenAtUtc);
                }

                _logger.LogInformation(
                    "ActivityCollector: observation gap detected ({Gap}s).",
                    gap);
            }
        }

        _lastObservationUtc = now;

        if (_current == null)
        {
            _current = OpenInterval(obs, now);
            return;
        }

        // Active -> Idle transition.
        if (!_current.IsIdle && obs.IsIdle)
        {
            var idleStartedAt = now;

            if (_lastIdleMilliseconds >=
                (uint)(_config.IdleThresholdSeconds * 1000))
            {
                idleStartedAt = now.AddMilliseconds(
                    -(double)_lastIdleMilliseconds);
            }

            // Prevent negative durations or overlap.
            if (idleStartedAt < _current.StartedAtUtc)
            {
                idleStartedAt = _current.StartedAtUtc;
            }

            if (_lastCompletedEndUtc.HasValue &&
                idleStartedAt < _lastCompletedEndUtc.Value)
            {
                idleStartedAt = _lastCompletedEndUtc.Value;
            }

            if (idleStartedAt > now)
            {
                idleStartedAt = now;
            }

            CloseCurrentInterval(idleStartedAt);

            _current = OpenInterval(obs, idleStartedAt);
            _current.LastSeenAtUtc = now;

            return;
        }

        if (_current.HasChanged(obs))
        {
            CloseCurrentInterval(now);
            _current = OpenInterval(obs, now);
        }
        else
        {
            _current.LastSeenAtUtc = now;
        }
    }

    private static ActiveInterval OpenInterval(WindowObservation obs, DateTime startUtc)
    {
        return new ActiveInterval
        {
            ProcessName = obs.ProcessName,
            WindowTitle = obs.WindowTitle,
            WebsiteUrl = obs.WebsiteUrl,
            IsIdle = obs.IsIdle,
            StartedAtUtc = startUtc,
            LastSeenAtUtc = startUtc
        };
    }

    private void CloseCurrentInterval(DateTime endUtc)
    {
        if (_current == null) return;
        if (endUtc < _current.StartedAtUtc)
        {
            _current = null;
            return;
        }
        var duration = (int)(endUtc - _current.StartedAtUtc).TotalSeconds;

        if (duration >= _config.MinIntervalDurationSeconds)
        {
            var interval = new CompletedActivityInterval
            {
                ClientEventId = Guid.NewGuid(),
                ActivityType = _current.IsIdle
                    ? "Idle"
                    : string.IsNullOrEmpty(_current.WebsiteUrl)
                        ? "ApplicationUsage"
                        : "WebsiteVisit",
                ApplicationName = _current.IsIdle ? null : _current.ProcessName,
                WindowTitle = _current.IsIdle ? null : _current.WindowTitle,
                WebsiteUrl = _current.WebsiteUrl,
                StartedAtUtc = _current.StartedAtUtc,
                EndedAtUtc = endUtc
            };

            _queue.Enqueue(interval);

            _logger.LogDebug(
                "Interval closed: [{Type}] {App} {Duration}s",
                interval.ActivityType,
                interval.ApplicationName ?? interval.WebsiteUrl ?? "Idle",
                interval.DurationSeconds);
        }
        _lastCompletedEndUtc = endUtc;
        _current = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pollTimer.Dispose();
    }
}
