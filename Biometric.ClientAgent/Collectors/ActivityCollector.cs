using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text;
using Biometric.ClientAgent.Models;
using Biometric.ClientAgent.Native;
using Microsoft.Extensions.Logging;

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
    private readonly ConcurrentQueue<CompletedActivityInterval> _queue;
    private readonly ILogger<ActivityCollector> _logger;
    private readonly PeriodicTimer _pollTimer;

    private ActiveInterval? _current;
    private bool _disposed;

    public ActivityCollector(
        ClientAgentConfig config,
        ConcurrentQueue<CompletedActivityInterval> sharedQueue,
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

        // Website URL — populated by browser extension via local named pipe (future).
        // For now, we can infer from window title for known browsers.
        string? websiteUrl = TryExtractUrlFromTitle(processName, windowTitle);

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

    // ─────────────────────────────────────────────────────────────────────────
    // URL heuristic (until browser extension is built)
    // ─────────────────────────────────────────────────────────────────────────

    private static readonly HashSet<string> KnownBrowsers =
        new(StringComparer.OrdinalIgnoreCase)
        {
            "chrome", "msedge", "firefox", "opera", "brave", "vivaldi", "iexplore"
        };

    /// <summary>
    /// Browsers put the page title in the window title: "Page Title - Browser Name".
    /// We cannot extract the URL from the title reliably — that requires a browser
    /// extension or UI Automation. This method returns null until the extension is built.
    ///
    /// When the browser extension is added it will push URLs via a local named-pipe
    /// and the collector will read them from a shared dictionary keyed by process ID.
    /// </summary>
    private static string? TryExtractUrlFromTitle(string processName, string windowTitle)
    {
        // Placeholder: return null; extension will fill this in.
        return null;
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _pollTimer.Dispose();
    }
}
