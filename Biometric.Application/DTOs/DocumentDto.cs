namespace BiometricSystem.Biometric.Application.DTOs
{
    public class DocumentDto
    {
        public class CreateDocumentTypeDto
        {
            public string Name { get; set; } = string.Empty;
            public string? Description { get; set; }
        }
        public class AssignDocumentDto
        {
            public List<int> EmployeeId { get; set; } = [];
            public List<int> DocumentTypeId { get; set; } = [];
        }
        public class EmployeeDocResponseDto
        {
            public int RequirementId { get; set; }
            public int DocumentTypeId { get; set; }
            public string DocumentName { get; set; } = string.Empty;
            public string? Description { get; set; }
            public bool IsUploaded { get; set; }
            public string? FileName { get; set; }
        }
        public class DocumentTypeResponseDto
        {
            public int Id { get; set; }
            public string Name { get; set; } = string.Empty;
            public string? Description { get; set; }
            public bool IsActive { get; set; }
        }
        public class AdminDocumentResponseDto
        {
            public int RequirementId { get; set; }
            public int EmployeeId { get; set; }
            public string EmployeeCode { get; set; } = string.Empty;
            public string? EmployeeName { get; set; }
            public int DocumentTypeId { get; set; }
            public string DocumentName { get; set; } = string.Empty;
            public bool IsUploaded { get; set; }
            public string? FileName { get; set; }
            public DateTime AssignedAtUtc { get; set; }
            public DateTime? UploadedAtUtc { get; set; }
        }
    }
}
