namespace Biometric.ClientAgent.Models;

/// <summary>
/// Loaded from appsettings.json (or the shared config pushed by AgentService).
/// These values can be updated at runtime by polling the API.
/// </summary>
public class ClientAgentConfig
{
    // ── API connection ──────────────────────────────────────────────────────
    /// <summary>Base URL of the Biometric API, e.g. https://api.company.com</summary>
    public string ApiBaseUrl { get; set; } = string.Empty;

    /// <summary>Device access token issued during registration (stored encrypted by AgentService).</summary>
    public string DeviceAccessToken { get; set; } = string.Empty;

    // ── Screenshot settings ─────────────────────────────────────────────────
    /// <summary>
    /// How often to capture a screenshot (in seconds).
    /// Configurable by admin; default 300 (every 5 minutes).
    /// Set to 0 to disable screenshot capture entirely.
    /// </summary>
    public int ScreenshotIntervalSeconds { get; set; } = 300;

    /// <summary>JPEG quality (1–100). Lower = smaller file. Default 60.</summary>
    public int ScreenshotJpegQuality { get; set; } = 60;

    // ── Activity polling settings ───────────────────────────────────────────
    /// <summary>
    /// How often to sample the foreground window (in seconds).
    /// A short poll builds accurate intervals without submitting a row per poll.
    /// Default 3 seconds.
    /// </summary>
    public int ActivityPollIntervalSeconds { get; set; } = 3;

    /// <summary>
    /// Minimum duration (in seconds) an app/website must be in focus before
    /// a completed interval is queued for upload. Default 5 seconds.
    /// Prevents one-second flickers from polluting the log.
    /// </summary>
    public int MinIntervalDurationSeconds { get; set; } = 5;

    /// <summary>
    /// How many seconds of inactivity (no keyboard or mouse) before the
    /// session is classified as Idle. Default 60 seconds.
    /// </summary>
    public int IdleThresholdSeconds { get; set; } = 60;

    // ── Upload settings ─────────────────────────────────────────────────────
    /// <summary>
    /// How often to flush the pending activity queue to the API (seconds).
    /// Default 60 (every minute).
    /// </summary>
    public int ActivityUploadIntervalSeconds { get; set; } = 60;

    /// <summary>Maximum events per batch upload. Default 100.</summary>
    public int ActivityUploadBatchSize { get; set; } = 100;

    // ── Heartbeat ───────────────────────────────────────────────────────────
    /// <summary>Heartbeat interval in seconds. Default 60.</summary>
    public int HeartbeatIntervalSeconds { get; set; } = 60;

    // ── Privacy ─────────────────────────────────────────────────────────────
    /// <summary>Show a tray icon to let the employee know monitoring is active.</summary>
    public bool ShowTrayIcon { get; set; } = true;

    /// <summary>Display a brief notification on startup informing the employee.</summary>
    public bool ShowStartupNotification { get; set; } = true;
}
