using System.ComponentModel.DataAnnotations;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class CreateShiftDto
    {
        [Required]
        [StringLength(100, MinimumLength = 2)]
        public string Name { get; set; } = string.Empty;
        public TimeOnly StartTime { get; set; } = new(9, 0);
        public TimeOnly EndTime { get; set; } = new(18, 0);
        [Range(0, 240)]
        public int GraceMinutes { get; set; } = 10;
        [Range(1, 24)]
        public double FullDayMinHours { get; set; } = 8;
        [Range(1, 24)]
        public double HalfDayMinHours { get; set; } = 4;
        public bool IsActive { get; set; } = true;
        [Required]
        public string WeeklyOffDays { get; set; } = "Sunday,Saturday";
    }
}

