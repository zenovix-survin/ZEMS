namespace BiometricSystem.Biometric.Domain.Entities
{
    public class EmployeeMonitoringEvent
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public int ComputerDeviceId { get; set; }
        public string EventType { get; set; } = string.Empty;
        public string? Description { get; set; }
        public DateTime OccurredAtUtc { get; set; }
        public string Source { get; set; } = string.Empty;
        public Employee? Employee { get; set; }
        public ComputerDevice? ComputerDevice { get; set; }
    }
}
