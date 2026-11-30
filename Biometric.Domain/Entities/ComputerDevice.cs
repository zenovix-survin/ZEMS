namespace BiometricSystem.Biometric.Domain.Entities
{
    public class ComputerDevice
    {
        public int Id {  get; set; }
        public string MachineName { get; set; } = string.Empty;
        public string MacAddress { get; set; } = string.Empty;
        public string OperatingSystem { get; set; } = string.Empty;
        public DateTime? LastHeartbeatUtc {  get; set; } 
        public bool IsActive { get; set; }
        public DateTime RegisteredAtUtc { get; set; }
        // Enrollment credential hash. Used only for initial registration.
        public string? EnrollmentTokenHash { get; set; }
        public DateTime? EnrollmentTokenExpiresAtUtc { get; set; }

        // Hash of the device's issued access token.
        public string? DeviceAccessTokenHash { get; set; }

        public DateTime? DeviceAccessTokenExpiresAtUtc { get; set; }

        // Interactive ClientAgent monitoring status.
        public DateTime? LastClientHeartbeatUtc { get; set; }

        public string? ClientAgentVersion { get; set; }
        public ICollection<EmployeeComputerMapping> EmployeeMappings { get; set; }
    = new List<EmployeeComputerMapping>();
    }
}
