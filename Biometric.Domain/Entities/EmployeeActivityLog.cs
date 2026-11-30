namespace BiometricSystem.Biometric.Domain.Entities
{
    public class EmployeeActivityLog
    {
        public int Id { get; set; }
        public Guid ClientEventId { get; set; }
        public int EmployeeId { get; set; }
        public int ComputerDeviceId { get; set; }
        public string ActivityType { get; set; } = string.Empty; // ApplicationUsage, WebsiteVisit, Idle, Active
        public string? ApplicationName { get; set; } // chrome.exe, devenv.exe
        public string? WindowTitle { get; set; } // Active window title, when available
        public string? WebsiteUrl { get; set; } // Website URL, populated by the browser extension
        public DateTime StartedAtUtc { get; set; }
        public DateTime? EndedAtUtc { get; set; }
        public int DurationSeconds { get; set; }
        public string ProductivityCategory { get; set; } = "Unclassified";// Productive, Unproductive, Neutral, Unclassified
        public Employee? Employee { get; set; }
        public ComputerDevice? ComputerDevice { get; set; }
    }
}
