using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Domain.Entities
{
    public class AttendanceCorrectionRequest
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public DateOnly Date { get; set; }
        public int? DailyAttendanceId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? AdminRemark { get; set; }
        public CorrectionRequestStatus Status { get; set; } = CorrectionRequestStatus.Pending;
        public DateTime RaisedAtUtc { get; set; } = DateTime.UtcNow;
        public int? ReviewedByEmployeeId { get; set; }
        public Employee? Employee { get; set; }
    }
}
