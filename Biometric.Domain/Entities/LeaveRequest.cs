using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Domain.Entities
{
    public class LeaveRequest
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public DateOnly FromDate { get; set; }
        public DateOnly ToDate { get; set; }
        public bool IsHalfDay { get; set; }
        public string LeaveType { get; set; } = string.Empty;   
        public string? Reason { get; set; }
        public DateTime AppliedAtUtc { get; set; } = DateTime.UtcNow;
        public int? ReviewedByEmployeeId { get; set; }
        public LeaveStatus Status { get; set; } = LeaveStatus.Pending;
        public Employee? Employee { get; set; }
        public string? Remark { get; set; }
    }
}
