using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class AttendanceResponseDto
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = string.Empty;
        public string? EmployeeName { get; set; }
        public string? Department { get; set; }
        public DateOnly Date { get; set; }
        public DateTime? FirstIn { get; set; }
        public DateTime? LastOut { get; set; }
        public int WorkedMinutes { get; set; }
        public int BreakMinutes { get; set; }
        public AttendanceStatus Status { get; set; }
        public bool IsLate { get; set; }
        public int LateMinutes { get; set; }
        public bool IsEarlyExit { get; set; }
        public string? Remarks { get; set; }
        public string? DeductedLeaveType { get; set; }
        public decimal? DeductedDays { get; set; }
    }
}
