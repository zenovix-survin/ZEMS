namespace BiometricSystem.Biometric.Domain.Entities
{
    public class ProductivityRule
    {
        public int Id { get; set; }

        // Application or Website
        public string RuleType { get; set; } = string.Empty;

        // Example: chrome.exe or github.com
        public string MatchValue { get; set; } = string.Empty;

        // Productive, Unproductive, Neutral
        public string Classification { get; set; } = string.Empty;

        public bool IsActive { get; set; } = true;

        public int Priority { get; set; } = 1;

        public DateTime CreatedAtUtc { get; set; }

        public DateTime? UpdatedAtUtc { get; set; }
    }
}
