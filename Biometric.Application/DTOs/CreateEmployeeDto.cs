using System.ComponentModel.DataAnnotations;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class CreateEmployeeDto
    {
        [Required]
        [MaxLength(50)]
        public string EmployeeCode { get; set; } = string.Empty;

        [Required]
        [MaxLength(150)]
        public string FullName { get; set; } = string.Empty;

        [EmailAddress]
        public string? Email { get; set; }
        public int ShiftId { get; set; } = 1;
        public string? Department { get; set; }
        public string? Designation { get; set; }
        //public DateOnly? DateOfBirth { get; set; }
        public DateOnly JoinDate { get; set; }
    }
}
