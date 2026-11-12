using System.Security.Claims;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class CelebrationController : ControllerBase
    {
        private readonly ICelebrationService _celebrationService;

        public CelebrationController(ICelebrationService celebrationService)
        {
            _celebrationService = celebrationService;
        }

        /// <summary>
        /// Publish Employee of the Month recognition for one or multiple employees.
        /// </summary>
        /// 


        [HttpPost("publish")]
        public async Task<IActionResult> PublishRecognition(
    [FromBody] PublishRecognitionDto dto)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (!dto.PostedByEmployeeId.HasValue)
            {
                var empIdClaim = User.FindFirst("EmployeeId")?.Value;

                if (int.TryParse(empIdClaim, out int empId) && empId > 0)
                    dto.PostedByEmployeeId = empId;
            }

            if (string.IsNullOrWhiteSpace(dto.PostedByName))
            {
                dto.PostedByName = User.FindFirst(ClaimTypes.Name)?.Value;
            }

            if (dto.Type != CelebrationType.EmployeeOfTheMonth &&
                dto.Type != CelebrationType.EmployeeAppreciation)
            {
                return BadRequest(new
                {
                    message = "Invalid recognition type."
                });
            }

            try
            {
                var result = await _celebrationService.PublishRecognitionAsync(dto);

                return CreatedAtAction(
                    nameof(GetCelebrationPosts),
                    new { id = result.Id },
                    result);
            }
            catch (ArgumentException ex)
            {
                return BadRequest(new { message = ex.Message });
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(new { message = ex.Message });
            }
        }


        //[HttpPost("employee-of-the-month")]
        //public async Task<IActionResult> PublishEmployeeOfTheMonth([FromBody] PublishEmployeeOfTheMonthDto dto)
        //{
        //    if (!ModelState.IsValid)
        //    {
        //        return BadRequest(ModelState);
        //    }

        //    // If poster info is not explicitly provided, attempt to retrieve from JWT claims
        //    if (!dto.PostedByEmployeeId.HasValue)
        //    {
        //        var empIdClaim = User.FindFirst("EmployeeId")?.Value;
        //        if (int.TryParse(empIdClaim, out int empId) && empId > 0)
        //        {
        //            dto.PostedByEmployeeId = empId;
        //        }
        //    }

        //    if (string.IsNullOrWhiteSpace(dto.PostedByName))
        //    {
        //        var usernameClaim = User.FindFirst(ClaimTypes.Name)?.Value;
        //        if (!string.IsNullOrWhiteSpace(usernameClaim))
        //        {
        //            dto.PostedByName = usernameClaim;
        //        }
        //    }

        //    try
        //    {
        //        var result = await _celebrationService.PublishEmployeeOfTheMonthAsync(dto);
        //        return CreatedAtAction(nameof(GetCelebrationPosts), new { id = result.Id }, result);
        //    }
        //    catch (ArgumentException ex)
        //    {
        //        return BadRequest(new { message = ex.Message });
        //    }
        //    catch (InvalidOperationException ex)
        //    {
        //        return NotFound(new { message = ex.Message });
        //    }
        //}


        /// <summary>
        /// Get all celebration posts (Employee of the Month, Birthday, Work Anniversary).
        /// Optional filters by date and type.
        /// </summary>
        [HttpGet]
        public async Task<IActionResult> GetCelebrationPosts(
            [FromQuery] DateOnly? date,
            [FromQuery] CelebrationType? type)
        {
            var posts = await _celebrationService.GetCelebrationPostsAsync(date, type);
            return Ok(posts);
        }

        /// <summary>
        /// Get today's wishes and celebrations (automatically detects today's birthdays and work anniversaries).
        /// </summary>
        [HttpGet("today")]
        public async Task<IActionResult> GetTodayWishes()
        {
            var wishes = await _celebrationService.GetTodayWishesAsync();
            return Ok(wishes);
        }

        /// <summary>
        /// Get celebration notifications for the Admin Dashboard (upcoming birthdays & work anniversaries 1 week / 7 days in advance).
        /// </summary>
        [HttpGet("admin-notifications")]
        public async Task<IActionResult> GetAdminNotifications(
            [FromQuery] int daysInAdvance = 7,
            [FromQuery] DateOnly? referenceDate = null)
        {
            if (daysInAdvance < 0 || daysInAdvance > 60)
            {
                return BadRequest(new { message = "daysInAdvance must be between 0 and 60 days." });
            }

            var notifications = await _celebrationService.GetAdminCelebrationNotificationsAsync(daysInAdvance, referenceDate);
            return Ok(new
            {
                Count = notifications.Count,
                DaysInAdvance = daysInAdvance,
                Notifications = notifications
            });
        }

        /// <summary>
        /// Explicitly trigger the automatic detection and creation of daily birthday/anniversary wishes.
        /// </summary>
        [HttpPost("generate-daily")]
        public async Task<IActionResult> GenerateDailyWishes([FromQuery] DateOnly? date = null)
        {
            await _celebrationService.GenerateDailyCelebrationPostsAsync(date);
            return Ok(new { message = "Daily celebration check executed successfully.", date });
        }
    }
}
