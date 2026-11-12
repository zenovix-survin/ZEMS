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
        [Authorize(Roles = "Admin")]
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

        [HttpPost("{requirementId:int}/upload")]
        [Authorize(Roles = "Employee")]
        [Consumes("multipart/form-data")]
        public async Task<IActionResult> Upload(
           int requirementId,
           IFormFile file)
        {
            var employeeIdValue = User.FindFirstValue("employee_id");

            if (!int.TryParse(employeeIdValue, out var employeeId) ||
                employeeId <= 0)
            {
                return Forbid();
            }

            try
            {
                var uploaded = await _service.UploadDocumentAsync(
                    employeeId, requirementId, file);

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
    }
}
