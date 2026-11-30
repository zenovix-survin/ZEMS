namespace BiometricSystem.Biometric.Domain.Entities
{
    /// <summary>
    /// Per-computer monitoring configuration, pushed from the admin dashboard
    /// and read by the AgentService on registration so it can write the
    /// shared config file for the ClientAgent.
    ///
    /// All interval values are in seconds.  A value of 0 disables the feature.
    /// </summary>
    public class MonitoringConfig
    {
        public int Id { get; set; }

        /// <summary>FK to ComputerDevice. Null means global default.</summary>
        public int? ComputerDeviceId { get; set; }

        // ── Screenshot settings ─────────────────────────────────────────────
        /// <summary>
        /// How often to capture a screenshot (seconds).
        /// Default 300 (every 5 minutes).  0 = disabled.
        /// </summary>
        public int ScreenshotIntervalSeconds { get; set; } = 300;

        /// <summary>JPEG quality 1–100. Default 60.</summary>
        public int ScreenshotJpegQuality { get; set; } = 60;

        // ── Activity polling ────────────────────────────────────────────────
        /// <summary>How often ClientAgent polls the foreground window (seconds). Default 3.</summary>
        public int ActivityPollIntervalSeconds { get; set; } = 3;

        /// <summary>Minimum activity duration to log (seconds). Default 5.</summary>
        public int MinIntervalDurationSeconds { get; set; } = 5;

        /// <summary>Idle threshold — seconds without input → Idle. Default 60.</summary>
        public int IdleThresholdSeconds { get; set; } = 60;

        // ── Upload ──────────────────────────────────────────────────────────
        /// <summary>How often to flush the activity queue (seconds). Default 60.</summary>
        public int ActivityUploadIntervalSeconds { get; set; } = 60;

        /// <summary>Max events per batch. Default 100.</summary>
        public int ActivityUploadBatchSize { get; set; } = 100;

        // ── Privacy ─────────────────────────────────────────────────────────
        /// <summary>Show tray icon to employee. Default true.</summary>
        public bool ShowTrayIcon { get; set; } = true;

        /// <summary>Show startup notification. Default true.</summary>
        public bool ShowStartupNotification { get; set; } = true;

        public DateTime CreatedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? UpdatedAtUtc { get; set; }

        public ComputerDevice? ComputerDevice { get; set; }
    }
}
