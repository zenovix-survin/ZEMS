using System;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Domain.Entities
{
    public class TypingTestSession
    {
        public Guid Id { get; set; } = Guid.NewGuid();
        public int EmployeeId { get; set; }
        public Employee Employee { get; set; } = null!;
        public int PassageId { get; set; }
        public TypingPassage Passage { get; set; } = null!;
        public TypingMode Mode { get; set; }
        public DateTime StartedAtUtc { get; set; } = DateTime.UtcNow;
        public DateTime? CompletedAtUtc { get; set; }
        public bool IsCompleted { get; set; } = false;
        public int DurationSeconds { get; set; } = 180;
    }
}
