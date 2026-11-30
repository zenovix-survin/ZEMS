namespace BiometricSystem.Biometric.Domain.Entities
{
    public class Employee
    {
        public int Id { get; set; }
        public string EmployeeCode { get; set; } = default!;
        public string? FullName { get; set; }
        public string? Email { get; set; }
        public string? PhoneNumber { get; set; }
        public string? Department { get; set; } 
        public string? Designation { get; set; }
        public DateOnly? DateOfBirth { get; set; }
        public DateOnly JoinDate { get; set; }
        public int ShiftId { get; set; }
        public Shift? Shift { get; set; }
        public bool IsActive { get; set; } = true;
        public string? Address { get; set; }
        public string? EmergencyContactNumber { get; set; }
        public string? EmergencyContactName { get; set; }
        public string? BloodGroup { get; set; }

        public ICollection<EmployeeComputerMapping> ComputerMappings { get; set; }
    = new List<EmployeeComputerMapping>();
    }
}
