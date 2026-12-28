using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.ModelBinding;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Authorize]
    [Route("api/[controller]")]
    [ApiController]
    public class LeaveController : ControllerBase
    {
        private readonly ILeaveService _leaveService;

        public LeaveController(ILeaveService leaveService)
        {
            _leaveService = leaveService;
        }

        [HttpPost]
        public async Task<IActionResult> ApplyLeave(ApplyLeaveDto dto)
        {
            try
            {
                var employeeId = GetEmployeeId();

                if (employeeId == null)
                    return Unauthorized(new { message = "Please log in again." });

                return Ok(await _leaveService.ApplyLeaveAsync(employeeId.Value, dto));
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }

        [HttpGet("my")]
        public async Task<IActionResult> GetMyLeave()
        {
            var employeeId = GetEmployeeId();

            if (employeeId == null)
                return Unauthorized(new
                {
                    message = "Your token does not contain a valid employee ID. Please log in again."
                });

            return Ok(await _leaveService.GetMyLeaveAsync(employeeId.Value));
        }

        [HttpGet("my/balance")]
        public async Task<IActionResult> GetMyLeaveBalance(
            [FromQuery] int? year = null)
        {
            var employeeId = GetEmployeeId();

            if (employeeId == null)
                return Unauthorized(new
                {
                    message = "Your token does not contain a valid employee ID. Please log in again."
                });

            return Ok(await _leaveService.GetMyLeaveBalanceAsync(
                employeeId.Value, year));
        }

        [HttpPut("{leaveId:int}/cancel")]
        public async Task<IActionResult> CancelLeave(int leaveId)
        {
            try
            {
                var employeeId = GetEmployeeId();

                if (employeeId == null)
                    return Unauthorized(new { message = "Please log in again." });

                var cancelled = await _leaveService.CancelLeaveAsync(leaveId, employeeId.Value);
                return cancelled
                    ? Ok(new { message = "Leave request cancelled." })
                    : NotFound(new { message = "Leave request not found." });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("requests")]
        [HttpGet("all-requests")]
        public async Task<IActionResult> GetAllRequests(
            [FromQuery] LeaveStatus? status = null,
            [FromQuery] int? employeeId = null)
        {
            return Ok(await _leaveService.GetAllRequestsAsync(status, employeeId));
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("{leaveId:int}/approve")]
        public async Task<IActionResult> ApproveLeave(
            int leaveId,
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] ApproveLeaveDto? dto = null)
        {
            try
            {
                var employeeId = GetEmployeeId();
                var remark = dto?.Remark ?? "Approved by administrator";

                var approved = await _leaveService.ApproveLeaveAsync(leaveId, employeeId, remark);

                return approved
                    ? Ok(new { message = "Leave request approved." })
                    : NotFound(new { message = "Leave request not found." });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("{leaveId:int}/reject")]
        public async Task<IActionResult> RejectLeave(
            int leaveId,
            [FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)] RejectLeaveDto? dto = null)
        {
            try
            {
                var employeeId = GetEmployeeId();
                var remark = dto?.Remark ?? "Rejected by administrator";

                var rejected = await _leaveService.RejectLeaveAsync(
                    leaveId, employeeId, remark);

                return rejected
                    ? Ok(new { message = "Leave request rejected." })
                    : NotFound(new { message = "Leave request not found." });
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }


        [Authorize(Roles = "Admin")]
        [HttpPost("admin/add-balance")]
        public async Task<IActionResult> AdminAddLeave([FromBody] AdminAddLeaveDto dto)
        {
            try
            {
                var result = await _leaveService.AdminAddLeaveAsync(dto);
                return Ok(new { message = "Leave balance added successfully.", data = result });
            }
            catch (KeyNotFoundException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }

        private int? GetEmployeeId()
        {
            var value = User.FindFirst("employee_id")?.Value
                        ?? User.FindFirst("employeeId")?.Value;

            if (!int.TryParse(value, out var employeeId) || employeeId <= 0)
                return null;

            return employeeId;
        }
    }
}
