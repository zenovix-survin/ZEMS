using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PerformanceController : ControllerBase
    {
        private readonly IMonitoringService _monitoringService;

        public PerformanceController(IMonitoringService monitoringService)
        {
           _monitoringService = monitoringService;
        }
        [Authorize(Roles = "Admin")]
        [HttpGet("employees/{employeeId:int}/shift-performance")]
        public async Task<IActionResult> GetEmployeeShiftPerformance(int employeeId,[FromQuery] DateTime date)
        {
            if (employeeId <= 0)
            {
                return BadRequest(new
                {
                    message = "Invalid employee ID."
                });
            }

            if (date == default)
            {
                return BadRequest(new
                {
                    message = "Valid date is required."
                });
            }

            var result = await _monitoringService
                .GetEmployeeShiftPerformanceAsync(employeeId, date);

            return Ok(result);
        }

        [Authorize(Roles = "Admin")]
        [HttpGet("employees/{employeeId:int}/dashboard")]
        public async Task<IActionResult> GetEmployeeDashboard(
            int employeeId,
            [FromQuery] DateTime from,
            [FromQuery] DateTime to)
        {
            if (employeeId <= 0)
                return BadRequest(new { message = "Invalid employee ID." });

            if (from == default || to == default || to < from)
                return BadRequest(new { message = "Valid date range (from/to) is required." });

            if ((to.Date - from.Date).TotalDays >= 90)
            {
                return BadRequest(new
                {
                    message = "Report range cannot exceed 90 days."
                });
            }

            var result = await _monitoringService.GetEmployeeDashboardAsync(employeeId, from, to);
            return Ok(result);
        }
    }
}
