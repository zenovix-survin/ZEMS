namespace Biometric.ClientAgent.Models;

/// <summary>
/// Represents one sampled foreground-window observation.
/// The ActivityCollector accumulates these into completed intervals.
/// </summary>
public class WindowObservation
{
    public string ProcessName { get; init; } = string.Empty;
    public string WindowTitle { get; init; } = string.Empty;
    public string? WebsiteUrl { get; init; }
    public DateTime ObservedAtUtc { get; init; } = DateTime.UtcNow;
    public bool IsIdle { get; init; }
}

/// <summary>
/// A completed, closed activity interval ready to be uploaded to the API.
/// Corresponds exactly to EmployeeActivityRequestDto on the server side.
/// </summary>
public class CompletedActivityInterval
{
    /// <summary>
    /// Stable idempotency key. Generated once when the interval closes.
    /// The API uses this to deduplicate retried uploads.
    /// </summary>
    public Guid ClientEventId { get; init; } = Guid.NewGuid();

    public string ActivityType { get; init; } = string.Empty; // ApplicationUsage | WebsiteVisit | Idle
    public string? ApplicationName { get; init; }
    public string? WindowTitle { get; init; }
    public string? WebsiteUrl { get; init; }
    public DateTime StartedAtUtc { get; init; }
    public DateTime EndedAtUtc { get; init; }
    public int DurationSeconds => (int)(EndedAtUtc - StartedAtUtc).TotalSeconds;
}

/// <summary>
/// Tracks the currently open (not yet completed) activity window.
/// </summary>
public class ActiveInterval
{
    public string ProcessName { get; set; } = string.Empty;
    public string WindowTitle { get; set; } = string.Empty;
    public string? WebsiteUrl { get; set; }
    public bool IsIdle { get; set; }
    public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
    public DateTime LastSeenAtUtc { get; set; } = DateTime.UtcNow;

    /// <summary>Returns true when the new observation represents a different activity.</summary>
    public bool HasChanged(WindowObservation next)
    {
        if (next.IsIdle != IsIdle) return true;
        if (IsIdle) return false; // Idle continuation — same interval

        return !string.Equals(next.ProcessName, ProcessName, StringComparison.OrdinalIgnoreCase)
            || !string.Equals(next.WebsiteUrl, WebsiteUrl, StringComparison.OrdinalIgnoreCase);
    }
}
