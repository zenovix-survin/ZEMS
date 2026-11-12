namespace BiometricSystem.Biometric.Application.DTOs
{
    public class EmployeeResponseDto
    {
        public int Id { get; set; }

        public string EmployeeCode { get; set; } = string.Empty;

        public string FullName { get; set; } = string.Empty;

        public string? Email { get; set; } 

        public bool IsActive { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Department { get; set; }
        public string? Designation { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public DateOnly JoinDate { get; set; }
        //public int? ShiftId { get; set; }
        public string? ShiftName { get; set; }
        public string? Address { get; set; }
        public string? EmergencyContactNumber { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? BloodGroup { get; set; }
    }
}
