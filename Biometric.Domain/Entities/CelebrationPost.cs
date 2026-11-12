using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Domain.Entities
{
    public class CelebrationPost
    {
        public int Id { get; set; }
        public CelebrationType Type { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;

        // Poster details (if posted by a specific employee / admin)
        public int? PostedByEmployeeId { get; set; }
        public Employee? PostedByEmployee { get; set; }
        public string? PostedByName { get; set; }

        public DateOnly PostDate { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

        // Recognized employees (supports multiple employees for Employee of the Month)
        public ICollection<CelebrationPostEmployee> RecognizedEmployees { get; set; } = new List<CelebrationPostEmployee>();
    }
}
