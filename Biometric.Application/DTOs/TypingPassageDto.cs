using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class TypingPassageDto  //lists passsages for a mode
    {
        public int Id { get; set; }
        public TypingMode Mode { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public int WordCount { get; set; }
        public int DefaultDurationSeconds { get; set; }
        public bool HasPassed { get; set; }
    }
}
