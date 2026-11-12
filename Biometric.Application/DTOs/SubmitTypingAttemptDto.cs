using System;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class SubmitTypingAttemptDto //sent by emp
    {
        public Guid SessionId { get; set; }
        public string TypedText { get; set; } = string.Empty;
        //public int? ClientDurationSeconds { get; set; }
    }
}
