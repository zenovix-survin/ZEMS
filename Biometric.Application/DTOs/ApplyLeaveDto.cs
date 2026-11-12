using System.ComponentModel.DataAnnotations;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class ApplyLeaveDto
    {
        [Required]
        public string LeaveType { get; set; } = string.Empty;

        public DateOnly FromDate { get; set; }

        public DateOnly ToDate { get; set; }

        public bool IsHalfDay { get; set; }

        [Required]
        [MaxLength(1000)]
        public string Reason { get; set; } = string.Empty;
    }

    public class RejectLeaveDto
    {
        public string? Remark { get; set; }
    }

    public class ApproveLeaveDto
    {
        public string? Remark { get; set; }
    }
    public class AdminAddLeaveDto
    {
        [Required]
        public int EmployeeId { get; set; }

        [Required]
        public string LeaveType { get; set; } = "Paid Leave";

        [Range(0.5, 365)]
        public decimal Days { get; set; }

        public int? Year { get; set; }
        public string? Reason { get; set; }
    }
}
