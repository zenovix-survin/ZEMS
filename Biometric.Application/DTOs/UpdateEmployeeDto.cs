using System.ComponentModel.DataAnnotations;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class UpdateEmployeeDto
    {
        [Required]
        [MaxLength(150)]
        public string FullName { get; set; } = string.Empty;

        [EmailAddress]
        public string? Email { get; set; }
        public bool IsActive { get; set; } = true;
        public int ShiftId { get; set; }
        public int EmployeeId { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Department { get; set; }
        public string? Designation { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public DateOnly? JoinDate { get; set; }
        public string? Address { get; set; }
        public string? EmergencyContactNumber { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? BloodGroup { get; set; } 
    }
}
