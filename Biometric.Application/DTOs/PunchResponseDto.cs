namespace BiometricSystem.Biometric.Application.DTOs
{
    public class PunchResponseDto
    {
        public long Id { get; set; }

        public int EmployeeId { get; set; }

        public DateOnly Date { get; set; }

        public DateTime PunchTime { get; set; }

        public DateTime PunchTimeUtc { get; set; }

        public string? Time { get; set; }

        public string PunchType { get; set; } = string.Empty;
    }
}
