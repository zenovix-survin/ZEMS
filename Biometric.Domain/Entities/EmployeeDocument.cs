namespace BiometricSystem.Biometric.Domain.Entities
{
    public class EmployeeDocument
    {
        public int Id { get; set; }
        public int EmployeeId { get; set; }

        public Employee Employee { get; set; } = null!;

        public int DocumentTypeId { get; set; }

        public DocumentType DocumentType { get; set; } = null!;

        public DateTime AssignedAtUtc { get; set; } = DateTime.UtcNow;

        public bool IsUploaded { get; set; } = false;

        public string? FileName { get; set; }

        public string? StoredFileName { get; set; }

        public string? ContentType { get; set; }

    }
}
