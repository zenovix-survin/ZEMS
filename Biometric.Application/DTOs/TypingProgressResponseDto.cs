using System;
using System.Collections.Generic;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class TypingProgressResponseDto
    {
        public TypingMode CurrentUnlockedMode { get; set; } = TypingMode.Easy;
        public int EasyDistinctPassed { get; set; }
        public int MediumDistinctPassed { get; set; }
        public int HardDistinctPassed { get; set; }
        public int RequiredPerLevel { get; set; } = 3;
        public bool FinalCompleted { get; set; }
        public DateTime? FinalCompletedAtUtc { get; set; }
        public List<int> PassedPassageIds { get; set; } = new();
    }
}
