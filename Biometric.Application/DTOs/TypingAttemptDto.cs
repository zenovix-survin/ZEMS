using System;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class TypingAttemptDto // history of attempts
    {
        public int Id { get; set; }
        public int PassageId { get; set; }
        public string PassageTitle { get; set; } = string.Empty;
        public TypingMode Mode { get; set; }
        public double Wpm { get; set; }
        public double Accuracy { get; set; }
        public int TotalCharactersTyped { get; set; }
        public int CorrectCharacters { get; set; }
        public int ErrorCount { get; set; }
        public int TimeTakenSeconds { get; set; }
        public bool Passed { get; set; }
        public DateTime CompletedAtUtc { get; set; }
    }
}
