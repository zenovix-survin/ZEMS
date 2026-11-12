using System.ComponentModel.DataAnnotations;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class PublishEmployeeOfTheMonthDto
    {
        [Required(ErrorMessage = "At least one employee must be selected.")]
        [MinLength(1, ErrorMessage = "Please choose at least one employee.")]
        public List<int> EmployeeIds { get; set; } = new();

        [Required(ErrorMessage = "Shout out title is required.")]
        [MaxLength(200)]
        public string Title { get; set; } = string.Empty;

        [Required(ErrorMessage = "Appreciation message is required.")]
        [MaxLength(2000)]
        public string AppreciationMessage { get; set; } = string.Empty;

        public int? PostedByEmployeeId { get; set; }
        public string? PostedByName { get; set; }
        public DateOnly? PostDate { get; set; }
    }
    public class PublishRecognitionDto //common for both
    {
        public List<int> EmployeeIds { get; set; } = new();

        public CelebrationType Type { get; set; }

        public string Title { get; set; } = string.Empty;

        public string AppreciationMessage { get; set; } = string.Empty;

        public int? PostedByEmployeeId { get; set; }

        public string? PostedByName { get; set; }

        public DateOnly? PostDate { get; set; }
    }
    public class RecognizedEmployeeDto
    {
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Department { get; set; }
        public string? Designation { get; set; }
    }

    public class CelebrationPostResponseDto
    {
        public int Id { get; set; }
        public CelebrationType Type { get; set; }
        public string TypeName => Type.ToString();
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public int? PostedByEmployeeId { get; set; }
        public string? PostedByName { get; set; }
        public DateOnly PostDate { get; set; }
        public DateTime CreatedAt { get; set; }
        public List<RecognizedEmployeeDto> Employees { get; set; } = new();
    }

    public class CelebrationNotificationDto
    {
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string? Department { get; set; }
        public string? Designation { get; set; }
        public string EventType { get; set; } = string.Empty; // "Birthday" or "WorkAnniversary"
        public DateOnly OriginalDate { get; set; }
        public DateOnly UpcomingEventDate { get; set; }
        public int DaysRemaining { get; set; }
        public int? YearsCompleted { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public bool IsOneWeekNotice { get; set; }
    }
}
