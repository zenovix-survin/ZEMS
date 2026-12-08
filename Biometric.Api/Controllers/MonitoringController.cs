using BiometricSystem.Biometric.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using static BiometricSystem.Biometric.Application.DTOs.MonitoringDto;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class MonitoringController : ControllerBase
    {
        private readonly IMonitoringService _monitoringService;

        public MonitoringController(IMonitoringService monitoringService)
        {
            _monitoringService = monitoringService;
        }


        [Authorize(Roles = "Admin")]
        [HttpPost("devices/enroll")]
        public async Task<IActionResult> EnrollComputer(
    [FromBody] EnrollComputerRequestDto request)
        {
            var result = await _monitoringService.EnrollComputerAsync(request);

            if (result == null)
            {
                return NotFound(new
                {
                    message = "Active employee not found."
                });
            }

            return Ok(result);
        }

        // DEVICE REGISTRATION
        [AllowAnonymous]
        [HttpPost("register-device")]
        public async Task<IActionResult> RegisterDevice(
            [FromBody] RegisterComputerRequestDto request)
        {
            if (string.IsNullOrWhiteSpace(request.EnrollmentToken) ||
                string.IsNullOrWhiteSpace(request.MachineName) ||
                string.IsNullOrWhiteSpace(request.MacAddress))
            {
                return BadRequest(new
                {
                    message = "Required device registration information is missing."
                });
            }

            var result = await _monitoringService.RegisterComputerAsync(request);

            if (result == null)
            {
                return Unauthorized(new
                {
                    message = "Device registration failed. Verify the enrollment token and computer assignment."
                });
            }
            return Ok(result);
        }

        [AllowAnonymous]
        [HttpPost("refresh-device-token")]
        public async Task<IActionResult> RefreshDeviceToken()
        {
            var token = GetDeviceToken();

            if (token == null)
                return Unauthorized();

            var result = await _monitoringService.RefreshDeviceTokenAsync(token);

            if (result == null)
            {
                return Unauthorized(new
                {
                    message = "Device token is invalid, expired beyond the recovery period, or device is inactive."
                });
            }

            return Ok(result);
        }

        // DEVICE HEARTBEAT
        [AllowAnonymous]
        [HttpPost("heartbeat")]
        public async Task<IActionResult> Heartbeat(
            [FromBody] ComputerHeartbeatDto request)
        {
            var token = GetDeviceToken();

            if (token == null)
                return Unauthorized();

            var success = await _monitoringService.HeartbeatAsync(
                token,
                request);

            if (!success)
                return Unauthorized(new { message = "Invalid or inactive device." });

            return Ok(new
            {
                message = "Heartbeat received.",
                serverTimeUtc = DateTime.UtcNow
            });
        }

        // CLIENT AGENT STATUS
        [AllowAnonymous]
        [HttpPost("client-status")]
        public async Task<IActionResult> ClientStatus(
     [FromBody] ClientStatusDto request)
        {
            var token = GetDeviceToken();

            if (token == null)
                return Unauthorized();

            var windowsUserName =
                Request.Headers["X-Agent-Windows-User"].ToString();

            if (string.IsNullOrWhiteSpace(windowsUserName))
            {
                return Unauthorized(new
                {
                    message = "Windows user identity is missing."
                });
            }

            var result =
                await _monitoringService.UpdateClientStatusAsync(
                    token,
                    windowsUserName,
                    request);

            if (result == null)
            {
                return Unauthorized(new
                {
                    message = "Invalid device or Windows user identity."
                });
            }

            return Ok(result);
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("devices/{deviceId:int}/reassign")]
        public async Task<IActionResult> ReassignDevice(
    int deviceId,
    [FromBody] ReassignDeviceRequestDto request)
        {
            if (deviceId <= 0)
                return BadRequest(new { message = "Invalid device ID." });

            var success = await _monitoringService.ReassignDeviceAsync(
                deviceId,
                request);

            if (!success)
                return NotFound(new
                {
                    message = "Active device or employee not found."
                });

            return Ok(new
            {
                message = "Device reassigned successfully."
            });
        }

        // ACTIVITY BATCh
        [AllowAnonymous]
        [HttpPost("activities")]
        public async Task<IActionResult> SaveActivities(
    [FromBody] EmployeeActivityBatchDto request)
        {
            var token = GetDeviceToken();

            if (token == null)
                return Unauthorized();

            if (request?.Activities == null ||
                request.Activities.Count == 0 ||
                request.Activities.Count > 500)
            {
                return BadRequest(new
                {
                    message = "Activity batch must contain between 1 and 500 records."
                });
            }

            var windowsUserName =  Request.Headers["X-Agent-Windows-User"].ToString();

            if (string.IsNullOrWhiteSpace(windowsUserName))
                return Unauthorized(new { message = "Windows user identity is missing." });

            var result = await _monitoringService.SaveActivitiesAsync(
                token,
                windowsUserName,
                request);

            if (result == null)
                return Unauthorized(new
                {
                    message = "Invalid device or inactive employee mapping."
                });

            return Ok(result);
        }


        [AllowAnonymous]
        [HttpGet("device-config")]
        public async Task<IActionResult> GetDeviceConfig()
        {
            var token = GetDeviceToken();

            if (token == null)
                return Unauthorized();

            var result =
                await _monitoringService.GetDeviceMonitoringConfigAsync(token);

            if (result == null)
                return Unauthorized(new
                {
                    message = "Invalid device or inactive employee mapping."
                });

            return Ok(result);
        }

        // SCREENSHOT METADATA
        [AllowAnonymous]
        [HttpPost("screenshot")]
        [Consumes("multipart/form-data")]
        //[RequestSizeLimit(6 * 1024 * 1024)]
        public async Task<IActionResult> SaveScreenshot([FromForm] UploadScreenshotFormDto request)
        {
            var token = GetDeviceToken();
            if (token == null)
                return Unauthorized();

            if (request.File == null || request.File.Length == 0)
            {
                return BadRequest(new
                {
                    message = "Screenshot file is required."
                });
            }

            var windowsUserName =  Request.Headers["X-Agent-Windows-User"].ToString();

            if (string.IsNullOrWhiteSpace(windowsUserName))
                return Unauthorized(new { message = "Windows user identity is missing." });
            var success = await _monitoringService.SaveScreenshotAsync(
                token, windowsUserName, request);

            if (!success)
            {
                return BadRequest(new
                {
                    message = "Screenshot  could not be uploaded"
                });
            }

            return Ok(new
            {
                message = "Screenshot uploaded successfully."
            });
        }

        // GET EMPLOYEE SCREENSHOTS BY DATE
        [Authorize(Roles = "Admin")]
        [HttpGet("employees/{employeeId:int}/screenshots")]
        public async Task<IActionResult> GetEmployeeScreenshots(
            int employeeId,
            [FromQuery] DateTime date)
        {
            if (employeeId <= 0)
                return BadRequest(new { message = "Invalid employee ID." });

            if (date == default)
                return BadRequest(new { message = "Valid date is required." });

            var result = await _monitoringService.GetEmployeeScreenshotsAsync(
                employeeId,
                date);

            return Ok(result);
        }


        // GET PRIVATE SCREENSHOT FILE
        [Authorize(Roles = "Admin")]
        [HttpGet("screenshots/{screenshotId:int}/file")]
        public async Task<IActionResult> GetScreenshotFile(int screenshotId)
        {
            if (screenshotId <= 0)
                return BadRequest(new { message = "Invalid screenshot ID." });

            var result = await _monitoringService.GetScreenshotFileAsync(screenshotId);

            if (result == null || result.Value.FileStream == null)
                return NotFound(new { message = "Screenshot not found." });

            return File(
                result.Value.FileStream,
                result.Value.ContentType ?? "application/octet-stream"); 
               
        }

        // PRODUCTIVITY RULES
        [Authorize(Roles = "Admin")]
        [HttpGet("productivity-rules")]
        public async Task<IActionResult> GetProductivityRules()
        {
            var result =
                await _monitoringService.GetProductivityRulesAsync();

            return Ok(result);
        }

        [Authorize(Roles ="Admin")]
        [HttpPost("productivity-rules")]
        public async Task<IActionResult> CreateProductivityRule(
            [FromBody] ProductivityRuleDto request)
        {
            var result =
                await _monitoringService.CreateProductivityRuleAsync(request);

            return Ok(result);
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("productivity-rules/{id:int}")]
        public async Task<IActionResult> UpdateProductivityRule( int id, [FromBody] ProductivityRuleDto request)
        {
            var result = await _monitoringService.UpdateProductivityRuleAsync(id, request);
            if (result == null)
                return NotFound(new { message = "Productivity rule not found." });

            return Ok(result);
        }

        [Authorize(Roles = "Admin")]
        [HttpDelete("productivity-rules/{id:int}")]
        public async Task<IActionResult> DeleteProductivityRule(int id)
        {
            var success =
                await _monitoringService.DeleteProductivityRuleAsync(id);

            if (!success)
                return NotFound(new { message = "Productivity rule not found." });

            return Ok(new
            {
                message = "Productivity rule deleted successfully."
            });
        }

        // EMPLOYEE ACTIVITIES
        [Authorize(Roles = "Admin")]
        [HttpGet("employees/{employeeId:int}/activities")]
        public async Task<IActionResult> GetEmployeeActivities(
            int employeeId,
            [FromQuery] DateTime date)
        {
            if (employeeId <= 0)
                return BadRequest(new { message = "Invalid employee ID." });

            if (date == default)
                return BadRequest(new { message = "Valid date is required." });

            var result = await _monitoringService.GetEmployeeActivitiesAsync(employeeId, date);
            return Ok(result);
        }

        // EMPLOYEE TIMELINE
        [Authorize(Roles = "Admin")]
        [HttpGet("employees/{employeeId:int}/timeline")]
        public async Task<IActionResult> GetEmployeeTimeline(
            int employeeId,
            [FromQuery] DateTime date)
        {
            if (employeeId <= 0)
                return BadRequest(new { message = "Invalid employee ID." });

            if (date == default)
                return BadRequest(new { message = "Valid date is required." });

            var result = await _monitoringService.GetEmployeeTimelineAsync(employeeId, date);
            return Ok(result);
        }

        // EMPLOYEE USAGE SUMMARY
        [Authorize(Roles = "Admin")]
        [HttpGet("employees/{employeeId:int}/usage-summary")]
        public async Task<IActionResult> GetEmployeeUsageSummary(
            int employeeId,
            [FromQuery] DateTime date)
        {
            if (employeeId <= 0)
                return BadRequest(new { message = "Invalid employee ID." });

            if (date == default)
                return BadRequest(new { message = "Valid date is required." });

            var result = await _monitoringService.GetEmployeeUsageSummaryAsync(employeeId, date);
            return Ok(result);
        }

        // DEVICES
        [Authorize(Roles = "Admin")]
        [HttpGet("devices")]
        public async Task<IActionResult> GetDevices()
        {
            var result = await _monitoringService.GetDevicesAsync();
            return Ok(result);
        }

        [Authorize(Roles = "Admin")]
        [HttpDelete("devices/{deviceId:int}")]
        public async Task<IActionResult> DeactivateDevice(int deviceId)
        {
            if (deviceId <= 0)
                return BadRequest(new { message = "Invalid device ID." });

            var success = await _monitoringService.DeactivateDeviceAsync(deviceId);
            if (!success)
                return NotFound(new { message = "Active device not found." });

            return Ok(new { message = "Device deactivated successfully." });
        }

        // MONITORING CONFIG
        [Authorize(Roles = "Admin")]
        [HttpGet("config")]
        public async Task<IActionResult> GetMonitoringConfig([FromQuery] int? deviceId)
        {
            var result = await _monitoringService.GetMonitoringConfigAsync(deviceId);
            return Ok(result);
        }

        [Authorize(Roles = "Admin")]
        [HttpPut("config")]
        public async Task<IActionResult> UpsertMonitoringConfig([FromBody] MonitoringConfigDto request)
        {
            var result = await _monitoringService.UpsertMonitoringConfigAsync(request);
            return Ok(result);
        }

        // DEVICE TOKEN EXTRACTION
        private string? GetDeviceToken()
        {
            var authorizationHeader =
                Request.Headers.Authorization.ToString();

            if (string.IsNullOrWhiteSpace(authorizationHeader))
                return null;

            if (!authorizationHeader.StartsWith(
                "Bearer ",
                StringComparison.OrdinalIgnoreCase))
                return null;

            return authorizationHeader["Bearer ".Length..].Trim();

        }

    }
}