using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [ApiController]
    [Route("api/Feedback")]
    public class FeedbackController : ControllerBase
    {
        private readonly IFeedbackService _feedbackService;

        public FeedbackController(IFeedbackService feedbackService)
        {
            _feedbackService = feedbackService;
        }

        
        [Authorize(Roles = "Employee")]
        [HttpPost]
        public async Task<IActionResult> Submit(
            [FromBody] SubmitFeedbackDto dto)
        {
            var employeeId = GetEmployeeIdFromClaims();

            if (employeeId == null)
                return Unauthorized(new
                {
                    message = "Employee ID claim is missing from the login token."
                });

            try
            {
                var result = await _feedbackService.SubmitAsync(
                    employeeId.Value, dto);

                return Ok(result);
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<IActionResult> GetAll()
        {
            var feedbacks = await _feedbackService.GetAllAsync();
            return Ok(feedbacks);
        }

      
        [Authorize(Roles = "Admin")]
        [HttpPut("{id:int}/status")]
        public async Task<IActionResult> UpdateStatus(
            int id,
            [FromBody] UpdateFeedback dto)
        {
            var updated = await _feedbackService.UpdateStatusAsync(id, dto);

            if (!updated)
                return NotFound(new { message = "Feedback not found." });

            return NoContent();
        }

        [Authorize(Roles = "Admin")]
        [HttpDelete("{id:int}")]
        public async Task<IActionResult> Delete(int id)
        {
            var deleted = await _feedbackService.DeleteAsync(id);

            if (!deleted)
                return NotFound(new { message = "Feedback not found." });

            return NoContent();
        }

        private int? GetEmployeeIdFromClaims()
        {
            var claimValue =
                User.FindFirst("employeeId")?.Value ??
                User.FindFirst("EmployeeId")?.Value ??
                User.FindFirst("employee_id")?.Value;

            return int.TryParse(claimValue, out var employeeId)
                ? employeeId
                : null;
        }
    }
}