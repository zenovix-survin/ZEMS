using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class PunchController : ControllerBase
    {
        private readonly IPunchService _service;

        public PunchController(IPunchService service)
        {
            _service = service;
        }

        [HttpPost("simulate")]
        public async Task<IActionResult> Simulate(CreatePunchDto dto)
        {
            try
            {
                var punch = await _service.CreateAsync(dto);
                return Ok(punch);
            }
            catch (InvalidOperationException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
        }

        [HttpGet("employee/{employeeId:int}")]
        public async Task<IActionResult> GetByEmployee(int employeeId, [FromQuery] DateOnly? date = null)
        {
            return Ok(await _service.GetByEmployeeAsync(employeeId, date));
        }

        [Authorize(Roles = "Admin")]
        [HttpGet]
        public async Task<IActionResult> GetAll([FromQuery] int? employeeId = null, [FromQuery] DateOnly? date = null)
        {
            if (employeeId.HasValue)
            {
                return Ok(await _service.GetByEmployeeAsync(employeeId.Value, date));
            }
            return BadRequest(new { message = "employeeId is required." });
        }
    }
}
