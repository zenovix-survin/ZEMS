namespace BiometricSystem.Biometric.Application.DTOs
{
    public class HolidayResponseDto
    {
        public int Id { get; set; }
        public string Title { get; set; } = string.Empty;
        public DateOnly Date { get; set; }
        public string Day { get; set; } = string.Empty;
        public string Type { get; set; } = string.Empty;
    }
}
