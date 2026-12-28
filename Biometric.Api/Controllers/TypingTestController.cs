using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System;
using System.Threading.Tasks;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Authorize(Roles = "Admin,Employee")]
    [Route("api/[controller]")]
    [ApiController]
    public class TypingTestController : ControllerBase
    {
        private readonly ITypingService _typingService;

        public TypingTestController(ITypingService typingService)
        {
            _typingService = typingService;
        }

        private int? GetCurrentEmployeeId(int? testEmployeeId = null)
        {
            var claim = User.FindFirst("employee_id")?.Value;
            if (!string.IsNullOrEmpty(claim) && int.TryParse(claim, out var empId) && empId > 0)
            {
                return empId;
            }

            //if (testEmployeeId.HasValue && testEmployeeId.Value > 0)
            //{
            //    return testEmployeeId.Value;
            //}

            return null;
        }

        /// <summary>
        /// 1. Get employee's current typing mode, unlocked levels, and distinct passages passed.
        /// </summary>
        [HttpGet("progress")]
        public async Task<IActionResult> GetProgress([FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
                return Unauthorized(new { message = "Valid employee token is required." });

            try
            {
                var progress = await _typingService.GetEmployeeProgressAsync(empId.Value);
                return Ok(progress);
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 2. Get list of passages for the selected mode (if unlocked).
        /// </summary>
        [HttpGet("passages")]
        public async Task<IActionResult> GetPassages([FromQuery] TypingMode mode, [FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
                return Unauthorized(new { message = "Valid employee token or testEmployeeId is required." });

            try
            {
                var passages = await _typingService.GetPassagesForModeAsync(empId.Value, mode);
                return Ok(passages);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 3. Start a typing test on a selected passage. Returns session ID and server start timestamp.
        /// </summary>
        [HttpPost("start/{passageId:int}")]
        public async Task<IActionResult> StartTest(int passageId, [FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
                return Unauthorized(new { message = "Valid employee token or testEmployeeId is required." });

            try
            {
                var session = await _typingService.StartTestAsync(empId.Value, passageId);
                return Ok(session);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 4. Submit typed text. Server calculates WPM, accuracy, errors, and checks for level unlock.
        /// </summary>
        [HttpPost("submit")]
        public async Task<IActionResult> SubmitTest([FromBody] SubmitTypingAttemptDto dto, [FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
                return Unauthorized(new { message = "Valid employee token or testEmployeeId is required." });

            if (dto.SessionId == Guid.Empty)
                return BadRequest(new { message = "Valid SessionId is required." });

            try
            {
                var result = await _typingService.SubmitTestAsync(empId.Value, dto);
                return Ok(result);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        /// <summary>
        /// 5. View employee's own previous attempt history.
        /// </summary>
        [HttpGet("history")]
        public async Task<IActionResult> GetHistory([FromQuery] int page = 1, [FromQuery] int pageSize = 20, [FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
                return Unauthorized(new { message = "Valid employee token or testEmployeeId is required." });

            var history = await _typingService.GetEmployeeHistoryAsync(empId.Value, page, pageSize);
            return Ok(history);
        }

        [HttpPost("admin/{employeeId:int}/generate-final-password")]
        [Authorize(Roles = "Admin")]
        public async Task<IActionResult> GenerateFinalPassword(int employeeId)
        {
            try
            {
                var password = await _typingService.GenerateFinalTestPasswordAsync(employeeId);
                return Ok(new { password });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        // 2. Employee verifies password BEFORE passage selection
        [HttpPost("verify-final-password")]
        [Authorize]
        public async Task<IActionResult> VerifyFinalPassword([FromBody] FinalTestPasswordDto dto)
        {
            var empId = GetCurrentEmployeeId();
            if (!empId.HasValue)
                return Unauthorized();
            if (string.IsNullOrWhiteSpace(dto?.Password))
                return BadRequest(new { message = "Password is required." });
            try
            {
                var isValid = await _typingService.VerifyFinalTestPasswordAsync(empId.Value, dto.Password);
                if (!isValid)
                    return BadRequest(new { message = "Invalid or expired authorization password." });
                return Ok(new { valid = true, message = "Password verified successfully." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        //3. emp select passage 
        //[HttpPost("start-final/{passageId:int}")]
        //[Authorize]
        //public async Task<IActionResult> StartFinalTest(
        //[FromRoute] int? passageId,
        //[FromQuery] int? passageIdQuery,
        //[FromBody] FinalTestPasswordDto dto)
        //{
        //    var empId = GetCurrentEmployeeId();
        //    if (!empId.HasValue)
        //        return Unauthorized();
        //    int targetPassageId = passageId ?? passageIdQuery ?? dto?.PassageId ?? 0;
        //    if (targetPassageId <= 0)
        //        return BadRequest(new { message = "Passage ID is required." });
        //    try
        //    {
        //        var session = await _typingService.StartFinalTestWithPasswordAsync(
        //            empId.Value, targetPassageId, dto.Password);
        //        return Ok(session);
        //    }
        //    catch (InvalidOperationException ex)
        //    {
        //        return BadRequest(new { message = ex.Message });
        //    }
        //}
    }
}
