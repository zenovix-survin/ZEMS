using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Domain.Entities
{
    public class TypingPassage
    {
        public int Id { get; set; }
        public TypingMode Mode { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public int WordCount { get; set; }
        public int DefaultDurationSeconds { get; set; } = 180; // 3 minutes standard
        public bool IsActive { get; set; } = true;
    }
}
