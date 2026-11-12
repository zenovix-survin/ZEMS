using System;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Domain.Entities
{
    public class TypingAttempt
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public Employee Employee { get; set; } = null!;
        public int PassageId { get; set; }
        public TypingPassage Passage { get; set; } = null!;
        public Guid? SessionId { get; set; }
        public TypingMode Mode { get; set; }
        public double Wpm { get; set; }
        public double Accuracy { get; set; }
        public int TotalCharactersTyped { get; set; }
        public int CorrectCharacters { get; set; }
        public int ErrorCount { get; set; }
        public int TimeTakenSeconds { get; set; }
        public bool Passed { get; set; } // WPM >= 45 && Accuracy >= 97%
        public DateTime CompletedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
