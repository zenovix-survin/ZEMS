namespace BiometricSystem.Biometric.Domain.Entities
{
    public class EmployeeScreenshot
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public int ComputerDeviceId { get; set; }
        public DateTime CapturedAtUtc { get; set; }

        // Relative storage location/key, not an absolute employee-PC path.
        public string StorageKey { get; set; } = string.Empty;
        public string ContentType { get; set; } = "image/jpeg";
        public long FileSizeBytes { get; set; }
        public Employee? Employee { get; set; }
        public ComputerDevice? ComputerDevice { get; set; }
    }
}
