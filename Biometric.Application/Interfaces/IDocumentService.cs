
using Microsoft.AspNetCore.Http;
using static BiometricSystem.Biometric.Application.DTOs.DocumentDto;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface IDocumentService
    {
        Task<List<DocumentTypeResponseDto>> GetDocumentTypesAsync();

        Task<DocumentTypeResponseDto> CreateDocumentTypeAsync(
            CreateDocumentTypeDto dto);

        Task<bool> AssignDocumentAsync(AssignDocumentDto dto);

        Task<List<EmployeeDocResponseDto>>
            GetMyRequiredDocumentsAsync(int employeeId);

        Task<bool> UploadDocumentAsync(
       int employeeId,
       int requirementId,
       IFormFile file);

        Task<bool> UploadProfileDocumentsAsync(
         int employeeId,
         List<IFormFile> files,
         List<int> documentTypeIds);

        Task<List<AdminDocumentResponseDto>>
            GetAllEmployeeDocumentsAsync();

        Task<(byte[] Content, string ContentType, string FileName)?>
            DownloadDocumentAsync(int requirementId);
    }
}