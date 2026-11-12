using System.ComponentModel.DataAnnotations;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class CreatePunchDto
    {
        [Required]
        public int EmployeeId { get; set; }
        public int? DeviceId { get; set; }
        public string? DeviceUserId { get; set; }
        public DateTime PunchTimeUtc { get; set; }

        [RegularExpression("In|Out|Unknown")]
        public string PunchType { get; set; } = "Unknown";
    }
}
