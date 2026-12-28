using System.Threading.Tasks;
using BiometricSystem.Biometric.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Authorize(Roles = "Admin")]
    [Route("api/[controller]")]
    [ApiController]
    public class AdminTypingController : ControllerBase
    {
        private readonly ITypingService _typingService;

        public AdminTypingController(ITypingService typingService)
        {
            _typingService = typingService;
        }

        /// <summary>
        /// Admin view of all employees' typing progress, top WPM, and final achievements.
        /// </summary>
        [HttpGet("dashboard")]
        public async Task<IActionResult> GetDashboard()
        {
            var overview = await _typingService.GetAdminOverviewAsync();
            return Ok(overview);
        }

        /// <summary>
        /// Admin view of a specific employee's attempt log.
        /// </summary>
        [HttpGet("employee/{employeeId:int}/attempts")]
        public async Task<IActionResult> GetEmployeeAttempts(int employeeId)
        {
            var attempts = await _typingService.GetEmployeeAttemptsForAdminAsync(employeeId);
            return Ok(attempts);
        }

        /// <summary>
        /// Ensure default 15 passages per mode are seeded into the database.
        /// </summary>
        //[HttpPost("seed-passages")]
        //public async Task<IActionResult> SeedPassages()
        //{
        //    await _typingService.SeedDefaultPassagesAsync();
        //    return Ok(new { message = "Default passages checked and seeded successfully." });
        //}
    }
}
