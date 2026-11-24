namespace BiometricSystem.Biometric.Domain.Entities
{
    public class ComputerDevice
    {
        public int Id {  get; set; }
        public string MachineName { get; set; }
        public string MacAddress { get; set; }
        public string OperatingSystem { get; set; }
        public DateTime? LastHeartBeatUtc {  get; set; }
        public bool IsActive { get; set; }
        public DateTime RegisteredAtUtc { get; set; }
    }
}
