namespace BiometricSystem.Biometric.Domain.Entities
{
    public class EmployeeDeviceMap
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public int DeviceId { get; set; }
        public string DeviceUserId { get; set; } = string.Empty;
    }
}
