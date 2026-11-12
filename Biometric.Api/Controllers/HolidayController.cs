using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Application.Services;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BiometricSystem.Biometric.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class HolidayController : ControllerBase
{
    private readonly IHolidayService _holidayService;

    public HolidayController(IHolidayService holidayService)
    {
        _holidayService = holidayService;
    }

    [HttpGet]
    public async Task<IActionResult> GetHolidays([FromQuery] int? year = null)
    {
        if (year.HasValue && (year.Value < 2000 || year.Value > 2100))
        {
            return BadRequest(new
            {
                message = "Year must be between 2000 and 2100."
            });
        }

        var holidays = await _holidayService.GetHolidaysAsync(year);
        return Ok(holidays);
    }

    [HttpPost]
    [Authorize(Roles = "Admin")]
    public async Task<IActionResult> CreateHoliday([FromBody] Holiday holiday)
    {
        try
        {
            var result = await _holidayService.CreateHolidayAsync(holiday);
            return CreatedAtAction(
                nameof(GetHolidays),
                new { year = holiday.Date.Year },
                result);
        }
        catch (InvalidOperationException ex)
        {
            return Conflict(new { message = ex.Message });
        }
    }
}