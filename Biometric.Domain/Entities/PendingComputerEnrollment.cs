namespace BiometricSystem.Biometric.Domain.Entities
{
    public class PendingComputerEnrollment //This entity represents an enrollment invitation, not a registered computer.
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public string WindowsUserName { get; set; } = string.Empty;
        public string EnrollmentTokenHash { get; set; } = string.Empty;
        public DateTime CreatedAtUtc { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public bool IsUsed { get; set; }
        public DateTime? UsedAtUtc { get; set; }
        public Employee? Employee { get; set; }
    }
}
