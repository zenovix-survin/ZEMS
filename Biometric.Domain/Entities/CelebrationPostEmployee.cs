namespace BiometricSystem.Biometric.Domain.Entities
{
    public class CelebrationPostEmployee
    {
        public int Id { get; set; }
        public int CelebrationPostId { get; set; }
        public CelebrationPost CelebrationPost { get; set; } = null!;

        public int EmployeeId { get; set; }
        public Employee Employee { get; set; } = null!;
    }
}
