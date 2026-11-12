using System;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class TypingTestDto //intialize test & carries
    {
        public Guid SessionId { get; set; }
        public int PassageId { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Content { get; set; } = string.Empty;
        public TypingMode Mode { get; set; }
        public int DurationSeconds { get; set; }
        public DateTime StartedAtUtc { get; set; }
    }
}
public class FinalTestPasswordDto
{
    public int? PassageId { get; set; }
    public string Password { get; set; } = string.Empty;
}