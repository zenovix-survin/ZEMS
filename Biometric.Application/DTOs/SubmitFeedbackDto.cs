using System.ComponentModel.DataAnnotations;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class SubmitFeedbackDto
    {
        public string Category { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;

        [Required]
        [MaxLength(5000)]
        public string Message { get; set; } = string.Empty;

        [Range(1, 5)]
        public int? Rating { get; set; }
        public bool IsAnonymous { get; set; }
    }
    public class UpdateFeedback
    {
        [RegularExpression("^(New|Reviewed|Resolved)$")]
        public string Status { get; set; } = "New";
        public string? AdminNotes { get; set; }
    }


    public class FeedbackResponse
    {
        public int Id { get; set; }

        public int? EmployeeId { get; set; }
        public string? EmployeeName { get; set; }
        public string? EmployeeCode { get; set; }
        public string? Department { get; set; }

        public string Category { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;

        public int? Rating { get; set; }
        public bool IsAnonymous { get; set; }

        public DateTime SubmittedAt { get; set; }

        public string Status { get; set; } = "New";
        public string? AdminNotes { get; set; }
    }
}