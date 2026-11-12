using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static BiometricSystem.Biometric.Application.DTOs.DocumentDto;

namespace BiometricSystem.Biometric.Application.Services
{
    public class DocumentService:IDocumentService
    {
        private readonly AppDbContext _context;
        private readonly string _storagePath;
        private const long MaxFileSize = 5 * 1024 * 1024;
        private static readonly HashSet<string> AllowedExtensions =
           new(StringComparer.OrdinalIgnoreCase)
           {
                ".pdf", ".jpg", ".jpeg", ".png"
           };
        public DocumentService(AppDbContext context, IConfiguration configuration)
        {
            _context = context;

            var configuredPath =
                configuration["DocumentStorage:Path"];

            _storagePath = Path.GetFullPath(
                string.IsNullOrWhiteSpace(configuredPath)
                    ? Path.Combine(
                        AppContext.BaseDirectory,
                        "App_Data",
                        "EmployeeDocuments")
                    : configuredPath);
        }

        // 1. Get document types for the admin dropdown
        public async Task<List<DocumentTypeResponseDto>> GetDocumentTypesAsync()
        {
            return await _context.DocumentTypes
                .AsNoTracking()
                .Where(d => d.IsActive)
                .OrderBy(d => d.Name)
                .Select(d => new DocumentTypeResponseDto
                {
                    Id = d.Id,
                    Name = d.Name,
                    Description = d.Description,
                    IsActive = d.IsActive
                })
                .ToListAsync();
        }

        // 2. Create a document type
        public async Task<DocumentTypeResponseDto>
            CreateDocumentTypeAsync(CreateDocumentTypeDto dto)
        {
            if (string.IsNullOrWhiteSpace(dto.Name))
                throw new ArgumentException(
                    "Document name is required.");

            var name = dto.Name.Trim();

            var exists = await _context.DocumentTypes.AnyAsync(
                d => d.Name == name);

            if (exists)
                throw new InvalidOperationException(
                    "This document type already exists.");

            var documentType = new DocumentType
            {
                Name = name,
                Description = dto.Description?.Trim(),
                IsActive = true
            };

            _context.DocumentTypes.Add(documentType);
            await _context.SaveChangesAsync();

            return new DocumentTypeResponseDto
            {
                Id = documentType.Id,
                Name = documentType.Name,
                Description = documentType.Description,
                IsActive = documentType.IsActive
            };
        }

        // 3. Assign multiple document types to multiple employees
        public async Task<bool> AssignDocumentAsync(
            AssignDocumentDto dto)
        {
            var employeeIds = dto.EmployeeId.Distinct().ToList();
            var documentTypeIds =
                dto.DocumentTypeId.Distinct().ToList();

            if (employeeIds.Count == 0 ||
                documentTypeIds.Count == 0)
            {
                throw new ArgumentException(
                    "Select at least one employee and one document type.");
            }

            var validEmployeeIds = await _context.Employees
                .Where(e => e.IsActive &&
                            employeeIds.Contains(e.Id))
                .Select(e => e.Id)
                .ToListAsync();

            if (validEmployeeIds.Count != employeeIds.Count)
                throw new ArgumentException(
                    "One or more employees do not exist or are inactive.");

            var validDocumentTypeIds =
                await _context.DocumentTypes
                    .Where(d => d.IsActive &&
                                documentTypeIds.Contains(d.Id))
                    .Select(d => d.Id)
                    .ToListAsync();

            if (validDocumentTypeIds.Count != documentTypeIds.Count)
                throw new ArgumentException(
                    "One or more document types do not exist or are inactive.");

            var existingAssignments =
                await _context.EmployeeDocuments
                    .Where(r =>
                        employeeIds.Contains(r.EmployeeId) &&
                        documentTypeIds.Contains(r.DocumentTypeId))
                    .Select(r => new
                    {
                        r.EmployeeId,
                        r.DocumentTypeId
                    })
                    .ToListAsync();

            var existingPairs = existingAssignments
                .Select(r => (r.EmployeeId, r.DocumentTypeId))
                .ToHashSet();

            var newAssignments = new List<EmployeeDocument>();

            foreach (var employeeId in employeeIds)
            {
                foreach (var documentTypeId in documentTypeIds)
                {
                    if (existingPairs.Contains(
                        (employeeId, documentTypeId)))
                    {
                        continue;
                    }

                    newAssignments.Add(
                        new EmployeeDocument
                        {
                            EmployeeId = employeeId,
                            DocumentTypeId = documentTypeId,
                            AssignedAtUtc = DateTime.UtcNow,
                            IsUploaded = false
                        });
                }
            }

            if (newAssignments.Count > 0)
            {
                _context.EmployeeDocuments
                    .AddRange(newAssignments);

                await _context.SaveChangesAsync();
            }

            return true;
        }
        // 4. Return only pending documents for this employee
        public async Task<List<EmployeeDocResponseDto>>
            GetMyRequiredDocumentsAsync(int employeeId)
        {
            return await _context.EmployeeDocuments
                .AsNoTracking()
                .Where(r =>
                    r.EmployeeId == employeeId &&
                    !r.IsUploaded &&
                    r.DocumentType.IsActive)
                .OrderBy(r => r.DocumentType.Name)
                .Select(r => new EmployeeDocResponseDto
                {
                    RequirementId = r.Id,
                    DocumentName = r.DocumentType.Name,
                    Description = r.DocumentType.Description
                })
                .ToListAsync();
        }
        // 5. Upload a document for the authenticated employee
        public async Task<bool> UploadDocumentAsync(
            int employeeId,
            int requirementId,
            IFormFile file)
        {
            if (file == null || file.Length == 0)
                throw new ArgumentException(
                    "Please select a file to upload.");

            if (file.Length > MaxFileSize)
                throw new ArgumentException(
                    "The maximum file size is 5 MB.");

            var extension = Path.GetExtension(file.FileName);

            if (string.IsNullOrWhiteSpace(extension) ||
                !AllowedExtensions.Contains(extension))
            {
                throw new ArgumentException(
                    "Only PDF, JPG, JPEG and PNG files are allowed.");
            }

            var requirement =
                await _context.EmployeeDocuments
                    .FirstOrDefaultAsync(r =>
                        r.Id == requirementId &&
                        r.EmployeeId == employeeId);

            if (requirement == null)
                return false;

            if (requirement.IsUploaded)
                throw new InvalidOperationException(
                    "This document has already been uploaded.");

            Directory.CreateDirectory(_storagePath);

            var storedFileName =
                $"{Guid.NewGuid():N}{extension.ToLowerInvariant()}";

            var fullPath = Path.Combine(
                _storagePath, storedFileName);

            await using (var stream = new FileStream(
                fullPath,
                FileMode.CreateNew,
                FileAccess.Write,
                FileShare.None))
            {
                await file.CopyToAsync(stream);
            }

            try
            {
                requirement.FileName =
                    Path.GetFileName(file.FileName);

                requirement.StoredFileName = storedFileName;

                // Do not trust the browser-provided content type.
                requirement.ContentType =
                    GetSafeContentType(extension);

                //requirement.UploadedAtUtc = DateTime.UtcNow;
                requirement.IsUploaded = true;

                await _context.SaveChangesAsync();
            }
            catch
            {
                if (File.Exists(fullPath))
                    File.Delete(fullPath);

                throw;
            }

            return true;
        }

        // 6. Admin views all employees' document requirements
        public async Task<List<AdminDocumentResponseDto>>
            GetAllEmployeeDocumentsAsync()
        {
            return await _context.EmployeeDocuments
                .AsNoTracking()
                .OrderBy(r => r.Employee.EmployeeCode)
                .ThenBy(r => r.DocumentType.Name)
                .Select(r => new AdminDocumentResponseDto
                {
                    RequirementId = r.Id,
                    EmployeeId = r.EmployeeId,
                    EmployeeCode = r.Employee.EmployeeCode,
                    EmployeeName = r.Employee.FullName,
                    DocumentName = r.DocumentType.Name,
                    IsUploaded = r.IsUploaded,
                    FileName = r.FileName,
                    AssignedAtUtc = r.AssignedAtUtc,
                   
                })
                .ToListAsync();
        }

        // 7. Return a file for the admin download endpoint
        public async Task<(
            byte[] Content,
            string ContentType,
            string FileName)?> DownloadDocumentAsync(
                int requirementId)
        {
            var requirement =
                await _context.EmployeeDocuments
                    .AsNoTracking()
                    .FirstOrDefaultAsync(r =>
                        r.Id == requirementId &&
                        r.IsUploaded);

            if (requirement == null ||
                string.IsNullOrWhiteSpace(
                    requirement.StoredFileName))
            {
                return null;
            }

            // StoredFileName is generated by this service.
            var safeStoredName =
                Path.GetFileName(requirement.StoredFileName);

            var fullPath = Path.Combine(
                _storagePath, safeStoredName);

            if (!File.Exists(fullPath))
                return null;

            var content = await File.ReadAllBytesAsync(fullPath);

            return (
                content,
                GetSafeContentType(
                    Path.GetExtension(safeStoredName)),
                requirement.FileName ?? "document");
        }

        private static string GetSafeContentType(string extension)
        {
            return extension.ToLowerInvariant() switch
            {
                ".pdf" => "application/pdf",
                ".jpg" or ".jpeg" => "image/jpeg",
                ".png" => "image/png",
                _ => "application/octet-stream"
            };
        }
    }
}
