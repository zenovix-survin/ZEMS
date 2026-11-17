using Microsoft.AspNetCore.Http;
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

        public string? Address { get; set; }
        public string? EmergencyContactNumber { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? BloodGroup { get; set; }

        public List<IFormFile>? Documents { get; set; }
        public List<int>? DocumentTypeIds { get; set; }
    }
}
