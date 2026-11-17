using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;
using static BiometricSystem.Biometric.Application.DTOs.DocumentDto;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class DocumentController : ControllerBase
    {
        private readonly IDocumentService _service;
        public DocumentController(IDocumentService service)
        {
            _service = service;
        }

        [HttpGet("types")]
        [Authorize(Roles = "Admin,Employee")]
        public async Task<IActionResult> GetDocumentTypes()
        {
            return Ok(await _service.GetDocumentTypesAsync());
        }

        [HttpPost("types")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> CreateDocumentType(
            CreateDocumentTypeDto dto)
        {
            try
            {
                var result = await _service.CreateDocumentTypeAsync(dto);
                return StatusCode(201, result);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }

        [HttpPost("assign")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Assign([FromBody] AssignDocumentDto dto)
        {
            try
            {
                var result = await _service.AssignDocumentAsync(dto);
                return result ? Ok() : NotFound();
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }

        [HttpGet("my-docs")]
        [Authorize(Roles = "Employee")]
        public async Task<IActionResult> GetMyRequiredDocuments()
        {
            var employeeIdValue = User.FindFirstValue("employee_id");

            if (!int.TryParse(employeeIdValue, out var employeeId) ||
                employeeId <= 0)
            {
                return Forbid();
            }

            var documents =
                await _service.GetMyRequiredDocumentsAsync(employeeId);

            return Ok(documents);
        }

        [HttpPost("{employeeId:int}/upload")]
        [Authorize(Roles = "Employee")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Upload(
    int employeeId,
    IFormFile file)
        {
            var tokenEmployeeId = User.FindFirstValue("employee_id");

            if (!int.TryParse(tokenEmployeeId, out var authenticatedEmployeeId) ||
                authenticatedEmployeeId != employeeId)
            {
                return Forbid();
            }

            try
            {
                var uploaded = await _service.UploadProfileDocumentsAsync(
                    employeeId,
                    new List<IFormFile> { file },
                    new List<int> { /* document type ID */ });

                return uploaded
                    ? Ok(new { message = "Document uploaded successfully." })
                    : NotFound();
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpGet("admin")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GetAllForAdmin()
        {
            return Ok(await _service.GetAllEmployeeDocumentsAsync());
        }

        [HttpGet("{requirementId:int}/download")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> Download(int requirementId)
        {
            var document =
                await _service.DownloadDocumentAsync(requirementId);

            if (document is null)
                return NotFound();

            return File(
                document.Value.Content,
                document.Value.ContentType,
                document.Value.FileName);
        }

        [HttpPost("profile-upload")]
        [Authorize(Roles = "Employee")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> UploadProfileDocuments(
    [FromForm] List<IFormFile> files,
    [FromForm] List<int> documentTypeIds)
        {
            var employeeIdValue = User.FindFirstValue("employee_id");

            if (!int.TryParse(employeeIdValue, out var employeeId) ||
                employeeId <= 0)
            {
                return Forbid();
            }

            try
            {
                var uploaded = await _service.UploadProfileDocumentsAsync(
                    employeeId,
                    files,
                    documentTypeIds);

                return uploaded
                    ? Ok(new { message = "Documents uploaded successfully." })
                    : BadRequest(new { message = "Document upload failed." });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return Conflict(new { message = ex.Message });
            }
        }
    }
}
