namespace BiometricSystem.Biometric.Domain.Entities
{
    public class Holiday
    {
        public int Id { get; set; }
        public DateOnly Date { get; set; }
        public string Title { get; set; } = string.Empty;
        public string Type { get; set; } = "Company";
    }
}
