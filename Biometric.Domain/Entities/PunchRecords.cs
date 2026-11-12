namespace BiometricSystem.Biometric.Domain.Entities
{
    public class PunchRecords
    {
        public long Id { get; set; }
        public int? DeviceId { get; set; }
        public int EmployeeId { get; set; }
        public string DeviceUserId { get; set; } = default!;
        public DateTime PunchTime { get; set; }
//        public int VerifyMode { get; set; }      // finger / face / card
        public DateTime ReceivedAt { get; set; } = DateTime.UtcNow;

        public string PunchType { get; set; } = "Unknown";  // In, Out, or Unknown
    }
}
