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
        CloseCurrentInterval(DateTime.UtcNow);
        _logger.LogInformation("ActivityCollector stopped.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Sampling
    // ─────────────────────────────────────────────────────────────────────────

    private WindowObservation SampleForegroundWindow()
    {
        var idleMs = NativeMethods.GetIdleMilliseconds();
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
                IsIdle = false,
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
        var browserState = BrowserActivityState.GetSnapshot();
        var browserProcess = string.Equals(processName, "chrome", StringComparison.OrdinalIgnoreCase)
            || string.Equals(processName, "msedge", StringComparison.OrdinalIgnoreCase);
        var stateIsFresh = browserState.ObservedAtUtc != default
            && (DateTime.UtcNow - browserState.ObservedAtUtc).TotalSeconds <= 10;
        var browserMatches = string.Equals(processName, "chrome", StringComparison.OrdinalIgnoreCase)
                && string.Equals(browserState.Browser, "Google Chrome", StringComparison.OrdinalIgnoreCase)
            || string.Equals(processName, "msedge", StringComparison.OrdinalIgnoreCase)
                && string.Equals(browserState.Browser, "Microsoft Edge", StringComparison.OrdinalIgnoreCase);

        if (browserProcess && browserMatches && browserState.Focused && stateIsFresh)
        {
            websiteUrl = browserState.Url;
            if (!string.IsNullOrWhiteSpace(browserState.Title))
                windowTitle = browserState.Title!;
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

        if (_current == null)
        {
            // First observation — open a new interval.
            _current = OpenInterval(obs, now);
            return;
        }

        if (_current.HasChanged(obs))
        {
            // Activity changed — close the old interval and open a new one.
            CloseCurrentInterval(now);
            _current = OpenInterval(obs, now);
        }
        else
        {
            // Same activity continues.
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

        _current = null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pollTimer.Dispose();
    }
}
