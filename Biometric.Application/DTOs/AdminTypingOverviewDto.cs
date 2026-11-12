using System;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.DTOs
{
    public class AdminTypingOverviewDto // open report for all
    {
        public int EmployeeId { get; set; }
        public string EmployeeCode { get; set; } = string.Empty;
        public string EmployeeName { get; set; } = string.Empty;
        public string Department { get; set; } = string.Empty;
        public TypingMode CurrentUnlockedMode { get; set; }
        public int EasyDistinctPassed { get; set; }
        public int MediumDistinctPassed { get; set; }
        public int HardDistinctPassed { get; set; }
        public bool FinalCompleted { get; set; }
        public DateTime? FinalCompletedAtUtc { get; set; }
        public double TopWpm { get; set; }
        public double TopAccuracy { get; set; }
        public int TotalAttempts { get; set; }
    }
}
