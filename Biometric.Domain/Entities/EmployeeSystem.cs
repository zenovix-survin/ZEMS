namespace BiometricSystem.Biometric.Domain.Entities
{
    public class EmployeeSystem
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public int ComputerDeviceId { get; set; }
        public string EventType { get; set; } = string.Empty;
        public DateTime OccurredAtUtc { get; set; }
        public string? Description { get; set; }
        public Employee? Employee { get; set; }
        public ComputerDevice? ComputerDevice { get; set; }
    }
}
