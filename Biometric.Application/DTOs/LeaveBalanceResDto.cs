namespace BiometricSystem.Biometric.Application.DTOs
{
    public class LeaveBalanceResDto
    {
        public string LeaveType { get; set; } = string.Empty;
        public decimal TotalAllowed { get; set; }
        public decimal Used { get; set; }
        public decimal Available { get; set; }
    }
}
