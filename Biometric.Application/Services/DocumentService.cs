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
        // 4. Return document status for this employee
        public async Task<List<EmployeeDocResponseDto>>
            GetMyRequiredDocumentsAsync(int employeeId)
        {
            var activeTypes = await _context.DocumentTypes
                .AsNoTracking()
                .Where(t => t.IsActive)
                .OrderBy(t => t.Name)
                .ToListAsync();

            var employeeDocs = await _context.EmployeeDocuments
                .AsNoTracking()
                .Where(r => r.EmployeeId == employeeId)
                .ToListAsync();

            var docsByTypeId = employeeDocs
                .GroupBy(r => r.DocumentTypeId)
                .ToDictionary(g => g.Key, g => g.First());

            var result = new List<EmployeeDocResponseDto>();

            foreach (var type in activeTypes)
            {
                docsByTypeId.TryGetValue(type.Id, out var empDoc);

                result.Add(new EmployeeDocResponseDto
                {
                    RequirementId = empDoc?.Id ?? 0,
                    DocumentTypeId = type.Id,
                    DocumentName = type.Name,
                    Description = type.Description,
                    IsUploaded = empDoc?.IsUploaded ?? false,
                    FileName = empDoc?.FileName
                });
            }

            return result;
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


        public async Task<bool> UploadProfileDocumentsAsync(
            int employeeId,
            List<IFormFile> files,
            List<int> documentTypeIds)
        {
            if (files == null || files.Count == 0)
                throw new ArgumentException("Please select documents.");

            if (documentTypeIds == null ||
                files.Count != documentTypeIds.Count)
                throw new ArgumentException(
                    "Each file must have a document type.");

            if (documentTypeIds.Any(id => id <= 0))
                throw new ArgumentException("Invalid document type.");

            if (documentTypeIds.Distinct().Count() != documentTypeIds.Count)
                throw new ArgumentException(
                    "Duplicate document types are not allowed in one upload.");

            var employeeExists = await _context.Employees
                .AnyAsync(e => e.Id == employeeId && e.IsActive);

            if (!employeeExists)
                throw new ArgumentException("Employee not found or inactive.");

            var validTypeIds = await _context.DocumentTypes
                .Where(d => d.IsActive &&
                            documentTypeIds.Contains(d.Id))
                .Select(d => d.Id)
                .ToListAsync();

            if (validTypeIds.Count != documentTypeIds.Count)
                throw new ArgumentException(
                    "One or more document types are invalid.");

            // Validate every file before saving anything.
            var extensions = new List<string>();

            for (int i = 0; i < files.Count; i++)
            {
                var file = files[i];

                if (file == null || file.Length == 0)
                    throw new ArgumentException(
                        $"File {i + 1} is empty.");

                if (file.Length > MaxFileSize)
                    throw new ArgumentException(
                        $"File {i + 1} exceeds the 5 MB limit.");

                var extension = Path.GetExtension(file.FileName);

                if (string.IsNullOrWhiteSpace(extension) ||
                    !AllowedExtensions.Contains(extension))
                    throw new ArgumentException(
                        $"Invalid file format for {file.FileName}.");

                extensions.Add(extension.ToLowerInvariant());
            }

            var existingDocuments = await _context.EmployeeDocuments
                .Where(d =>
                    d.EmployeeId == employeeId &&
                    documentTypeIds.Contains(d.DocumentTypeId))
                .ToListAsync();

            var newFilePaths = new List<string>();

            var uploadPlans = new List<(
                EmployeeDocument Record,
                bool IsNew,
                string StoredName,
                string OriginalName,
                string ContentType,
                string? OldStoredName,
                string FullPath)>();

            try
            {
                Directory.CreateDirectory(_storagePath);

                for (int i = 0; i < files.Count; i++)
                {
                    var file = files[i];
                    var typeId = documentTypeIds[i];

                    var existing = existingDocuments
                        .FirstOrDefault(d => d.DocumentTypeId == typeId);

                    var isNew = existing == null;

                    var record = existing ?? new EmployeeDocument
                    {
                        EmployeeId = employeeId,
                        DocumentTypeId = typeId,
                        AssignedAtUtc = DateTime.UtcNow
                    };

                    var oldStoredName = existing?.StoredFileName;

                    var storedName =
                        $"{Guid.NewGuid():N}{extensions[i]}";

                    var fullPath = Path.Combine(
                        _storagePath, storedName);

                    await using (var stream = new FileStream(
                        fullPath,
                        FileMode.CreateNew,
                        FileAccess.Write,
                        FileShare.None))
                    {
                        await file.CopyToAsync(stream);
                    }

                    newFilePaths.Add(fullPath);

                    uploadPlans.Add((
                        record,
                        isNew,
                        storedName,
                        Path.GetFileName(file.FileName),
                        GetSafeContentType(extensions[i]),
                        oldStoredName,
                        fullPath));
                }

                // Update existing records or add new records.
                foreach (var plan in uploadPlans)
                {
                    plan.Record.FileName = plan.OriginalName;
                    plan.Record.StoredFileName = plan.StoredName;
                    plan.Record.ContentType = plan.ContentType;
                    plan.Record.IsUploaded = true;

                    if (plan.IsNew)
                        _context.EmployeeDocuments.Add(plan.Record);
                }

                await _context.SaveChangesAsync();
            }
            catch
            {
                // Remove newly saved files if database saving fails.
                foreach (var path in newFilePaths)
                {
                    if (File.Exists(path))
                        File.Delete(path);
                }

                throw;
            }

            // Delete old physical files only after database saving succeeds.
            foreach (var plan in uploadPlans)
            {
                if (!string.IsNullOrWhiteSpace(plan.OldStoredName))
                {
                    var oldPath = Path.Combine(
                        _storagePath,
                        Path.GetFileName(plan.OldStoredName));

                    if (File.Exists(oldPath))
                    {
                        try
                        {
                            File.Delete(oldPath);
                        }
                        catch (IOException)
                        {
                            // Database already points to the new file.
                        }
                        catch (UnauthorizedAccessException)
                        {
                            // Old file cleanup can be retried separately.
                        }
                    }
                }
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
                    DocumentTypeId = r.DocumentTypeId,
                    DocumentName = r.DocumentType.Name,
                    IsUploaded = r.IsUploaded,
                    FileName = r.FileName,
                    AssignedAtUtc = r.AssignedAtUtc,
                    UploadedAtUtc = r.IsUploaded ? r.AssignedAtUtc : null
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
