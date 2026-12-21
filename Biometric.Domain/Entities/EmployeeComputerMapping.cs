namespace BiometricSystem.Biometric.Domain.Entities
{
    public class EmployeeComputerMapping
    { 
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public int ComputerDeviceId { get; set; }
        public string WindowsUserName { get; set; } = string.Empty;
        public bool IsActive { get; set; }
        public DateTime AssignedAtUtc { get; set; }
        public DateTime? UnassignedAtUtc { get; set; }

        public DateTime? LiveScreenAuthorizedAtUtc { get; set; }
        public DateTime? LiveScreenAuthorizedAssignmentUtc { get; set; }
        public int? LiveScreenPolicyVersion { get; set; }

        public Employee? Employee { get; set; }
        public ComputerDevice? ComputerDevice { get; set; }
    }
}
