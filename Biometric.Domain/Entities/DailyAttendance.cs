using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Domain.Entities
{
    public class DailyAttendance
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public DateOnly Date { get; set; }
        public DateTime? FirstIn { get; set; }
        public DateTime? LastOut { get; set; }
        public int WorkedMinutes { get; set; }
        public int BreakMinutes  { get; set; }
        public AttendanceStatus Status { get; set; }
        public bool IsLate { get; set; }
        public int LateMinutes { get; set; }
        public bool IsEarlyExit { get; set; }
        public int EarlyExitMinutes { get; set; }
        public string? Remarks { get; set; }
        public DateTime ProcessedAt { get; set; }
        public string? DeductedLeaveType { get; set; } //upl pl
        public decimal? DeductedDays { get; set; }
    }
}
