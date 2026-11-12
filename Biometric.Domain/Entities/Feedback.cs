
using System.ComponentModel.DataAnnotations;

namespace BiometricSystem.Biometric.Domain.Entities
{
    public class Feedback
    {

            public int Id { get; set; } 

            // Null when feedback is anonymous
            public int? EmployeeId { get; set; }
            public Employee? Employee { get; set; }

            // Employee details are stored as snapshots for non-anonymous feedback
            public string? EmployeeName { get; set; }
            public string? EmployeeCode { get; set; }
            public string? Department { get; set; }
            public string Category { get; set; } = string.Empty;
            public string Subject { get; set; } = string.Empty;
            [Required]
            public string Message { get; set; } = string.Empty;
            public int? Rating { get; set; }
            public bool IsAnonymous { get; set; }
            public DateTime SubmittedAtUtc { get; set; } = DateTime.UtcNow;
            public string Status { get; set; } = "New";
            public string? AdminNotes { get; set; }
    }
}
