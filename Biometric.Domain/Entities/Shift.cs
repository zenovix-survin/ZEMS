namespace BiometricSystem.Biometric.Domain.Entities
{
    public class Shift
    {
        public int Id { get; set; }
        public string Name { get; set; } = default!;
        public TimeOnly StartTime { get; set; } = new(9, 0);
        public TimeOnly EndTime { get; set; } = new(18, 0);
        public int GraceMinutes { get; set; } = 10;
        public double FullDayMinHours { get; set; } = 8;
        public double HalfDayMinHours { get; set; } = 4;
        public string WeeklyOffDays { get; set; } = "Sunday,Saturday";
        public bool IsActive { get; set; } = true;

    }
}
