using BiometricSystem.Biometric.Domain.Enums;
using System.ComponentModel.DataAnnotations;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class RaiseCorrectionRequestDto
    {
        [Required]
        [MaxLength(1000)]
        public string Reason { get; set; } = string.Empty;
    }

    public class CorrectionRequestResponseDto
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = string.Empty;
        public string EmployeeName { get; set; } = string.Empty;
        public DateOnly Date { get; set; }
        public int? DailyAttendanceId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? AdminRemark { get; set; }
        public string Status { get; set; } = string.Empty;
        public DateTime RaisedAtUtc { get; set; }
        public string AttendanceStatus { get; set; } = string.Empty;
    }

    public class ReviewCorrectionRequestDto
    {
        public string? AdminRemark { get; set; }
    }
}
