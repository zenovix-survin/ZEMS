namespace BiometricSystem.Biometric.Domain.Entities
{
    public class User
    {
        public int Id { get; set; }
        public string Username { get; set; } = default!; 
        public string PasswordHash { get; set; } = default!;
        public string Role { get; set; } = "Employee";  
        public int? EmployeeId { get; set; }
        public Employee? Employee { get; set; }
        public bool IsActive { get; set; } = true;
    }
}
