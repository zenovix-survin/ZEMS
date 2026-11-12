namespace BiometricSystem.Biometric.Domain.Entities
{
    public class LeaveAccrual
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }
        public int Year { get; set; }
        public int Month { get; set; }
        public string LeaveType { get; set; } = "Paid Leave";
        public decimal CreditedDays { get; set; } = 1.5m;
        public DateTime CreditedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
