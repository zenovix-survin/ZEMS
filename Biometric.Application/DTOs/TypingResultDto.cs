using System;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class TypingResultDto //detaild score breakdown
    {
        public int AttemptId { get; set; }
        public double Wpm { get; set; }
        public double Accuracy { get; set; }
        public int TotalCharactersTyped { get; set; }
        public int CorrectCharacters { get; set; }
        public int ErrorCount { get; set; }
        public int TimeTakenSeconds { get; set; }
        public bool Passed { get; set; }
        public TypingMode Mode { get; set; }
        public int DistinctPassagesPassedInMode { get; set; }
        public int TotalRequiredInMode { get; set; } = 3;
        public bool NextLevelUnlocked { get; set; }
        public TypingMode? NextUnlockedMode { get; set; }
        public bool IsFinalAchievement { get; set; }
        public string Message { get; set; } = string.Empty;
    }
}
