using System;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Domain.Entities
{
    public class EmployeeTypingProgress //track employee progress
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public Employee Employee { get; set; } = null!;
        public TypingMode CurrentUnlockedMode { get; set; } = TypingMode.Easy;
        public bool FinalCompleted { get; set; } = false;
        public DateTime? FinalCompletedAtUtc { get; set; }
        public DateTime UpdatedAtUtc { get; set; } = DateTime.UtcNow;
        public string? FinalTestPassword { get; set; }
        public DateTime? FinalTestPasswordExpiryUtc { get; set; }
        public bool FinalTestPasswordUsed { get; set; } = false;
    }
}
