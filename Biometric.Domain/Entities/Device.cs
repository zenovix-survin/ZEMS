namespace BiometricSystem.Biometric.Domain.Entities
{
    public class Device
    {
        public int Id { get; set; }
        public string Name { get; set; } = default!;
        public string IpAddress { get; set; } = default!;
        public DateTime? LastSyncTime { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
