namespace BiometricSystem.Biometric.Application.DTOs
{
    public class ShiftResponseDto
    {
        public int Id { get; set; }
        public string Name { get; set; } = string.Empty;
        public TimeOnly StartTime { get; set; }
        public TimeOnly EndTime { get; set; }
        public int GraceMinutes { get; set; }
        public double FullDayMinHours { get; set; }
        public double HalfDayMinHours { get; set; }
        public string WeeklyOffDays { get; set; } = string.Empty;
        public bool IsActive { get; set; }
    }
}
