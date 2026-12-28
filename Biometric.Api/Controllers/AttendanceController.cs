using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Authorize(Roles ="Admin")]
    [Route("api/[controller]")]
    [ApiController]
    public class AttendanceController : ControllerBase
    {
        private readonly IAttendanceProcessor _service;

        public AttendanceController(IAttendanceProcessor service)
        {
            _service = service;
        }

        [HttpGet]
        public async Task<IActionResult> Get(
            [FromQuery] DateOnly? from,
            [FromQuery] DateOnly? to,
            [FromQuery] int? employeeId,
            [FromQuery] string? department,
            [FromQuery] AttendanceStatus? status,
            [FromQuery] int page = 1,
            [FromQuery] int pageSize = 20)
        {
            if (from.HasValue != to.HasValue)
            {
                return BadRequest(new
                {
                    message = "Provide both from and to dates."
                });
            }

            var startDate = from ?? DateOnly.FromDateTime(DateTime.UtcNow);
            var endDate = to ?? startDate;

            if (startDate > endDate)
            {
                return BadRequest(new
                {
                    message = "'from' must be on or before 'to'."
                });
            }

            if (endDate.DayNumber - startDate.DayNumber > 366)
            {
                return BadRequest(new
                {
                    message = "The date range cannot exceed 367 calendar days."
                });
            }

            if (employeeId <= 0)
            {
                return BadRequest(new
                {
                    message = "employeeId must be greater than zero."
                });
            }

            if (page < 1 || pageSize < 1 || pageSize > 100)
            {
                return BadRequest(new
                {
                    message = "page must be positive and pageSize must be between 1 and 100."
                });
            }

            var result = await _service.GetAsync(
                startDate,
                endDate,
                employeeId,
                department,
                status,
                page,
                pageSize);

            return Ok(new
            {
                result.Items,
                result.TotalCount,
                Page = page,
                PageSize = pageSize,
                TotalPages = (int)Math.Ceiling(
                    result.TotalCount / (double)pageSize)
            });
        }

        [HttpPost("process")]
        public async Task<IActionResult> Process(   
    [FromQuery] int employeeId,
    [FromQuery] DateOnly date)
        {
            try
            {
                await _service.ProcessDayAsync(employeeId, date);

                return Ok(new
                {
                    message = "Attendance processed successfully.",
                    employeeId,
                    date
                });
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }

        [HttpPost("processrange")]
        [HttpPost("process-range")]
        public async Task<IActionResult> ProcessRange(
    [FromQuery] int employeeId,
    [FromQuery] DateOnly from,
    [FromQuery] DateOnly to)
        {
            if (employeeId <= 0)
                return BadRequest(new { message = "Invalid employee ID." });

            if (from > to)
                return BadRequest(new { message = "From date cannot be after to date." });

            if (to.DayNumber - from.DayNumber > 366)
                return BadRequest(new { message = "Maximum date range is 367 days." });

            try
            {
                await _service.ProcessDateRangeAsync(
                    employeeId, from, to);

                return Ok(new
                {
                    message = "Attendance date range processed successfully.",
                    employeeId,
                    from,
                    to
                });
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }
    }
}
