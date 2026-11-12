using System.ComponentModel.DataAnnotations;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class UpdateMyProfileDto
    {
        [Required]
        [MaxLength(150)]
        public string FullName { get; set; } = string.Empty;

        [EmailAddress]
        public string? Email { get; set; }

        [Phone]
        [MaxLength(20)]
        public string? PhoneNumber { get; set; }
    }
}
