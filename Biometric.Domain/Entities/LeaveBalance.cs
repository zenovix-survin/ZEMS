namespace BiometricSystem.Biometric.Domain.Entities
{
    public class LeaveBalance
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public Employee Employee { get; set; } = null!;
        public string LeaveType { get; set; } = string.Empty;
        public int Year { get; set; }
        public decimal TotalAllowed { get; set; }
        public decimal Used { get; set; }
    }
}
