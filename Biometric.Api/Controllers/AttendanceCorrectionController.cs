using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Authorize(Roles = "Admin")]
    [Route("api/[controller]")]
    [ApiController]
    public class AttendanceCorrectionController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IAttendanceProcessor _attendanceProcessor;

        public AttendanceCorrectionController(AppDbContext db, IAttendanceProcessor attendanceProcessor)
        {
            _db = db;
            _attendanceProcessor = attendanceProcessor;
        }

        [HttpGet]
        public async Task<IActionResult> GetAll(
            [FromQuery] CorrectionRequestStatus? status = null,
            [FromQuery] int? employeeId = null)
        {
            var query = _db.AttendanceCorrectionRequests
                .AsNoTracking()
                .Include(r => r.Employee)
                .AsQueryable();

            if (status.HasValue)
                query = query.Where(r => r.Status == status.Value);

            if (employeeId.HasValue)
                query = query.Where(r => r.EmployeeId == employeeId.Value);

            var results = await query
                .OrderByDescending(r => r.RaisedAtUtc)
                .Select(r => new CorrectionRequestResponseDto
                {
                    Id = r.Id,
                    EmployeeId = r.EmployeeId,
                    EmployeeCode = r.Employee != null ? r.Employee.EmployeeCode : string.Empty,
                    EmployeeName = r.Employee != null ? (r.Employee.FullName ?? string.Empty) : string.Empty,
                    Date = r.Date,
                    DailyAttendanceId = r.DailyAttendanceId,
                    Reason = r.Reason,
                    AdminRemark = r.AdminRemark,
                    Status = r.Status.ToString(),
                    RaisedAtUtc = r.RaisedAtUtc,
                    AttendanceStatus = r.DailyAttendanceId.HasValue
                        ? _db.DailyAttendances
                            .Where(a => a.Id == r.DailyAttendanceId.Value)
                            .Select(a => a.Status.ToString())
                            .FirstOrDefault() ?? string.Empty
                        : string.Empty
                })
                .ToListAsync();

            return Ok(results);
        }

        [HttpPut("{id:int}/approve")]
        public async Task<IActionResult> Approve(int id, [FromBody] ReviewCorrectionRequestDto? dto = null)
        {
            var request = await _db.AttendanceCorrectionRequests.FindAsync(id);
            if (request == null)
                return NotFound(new { message = "Correction request not found." });

            if (request.Status != CorrectionRequestStatus.Pending)
                return BadRequest(new { message = "Only pending requests can be approved." });

            request.Status = CorrectionRequestStatus.Approved;
            request.AdminRemark = dto?.AdminRemark?.Trim() ?? "Approved by admin";

            // If an attendance record exists, we can update it or re-evaluate
            if (request.DailyAttendanceId.HasValue)
            {
                var att = await _db.DailyAttendances.FindAsync(request.DailyAttendanceId.Value);
                if (att != null)
                {
                    att.Remarks = $"Correction approved: {request.Reason}";
                    // If employee had MissingPunch or Incomplete, we can mark Present upon admin approval if desired
                    if (att.Status == AttendanceStatus.MissingPunch  || att.Status == AttendanceStatus.OnLeave)  //|| att.Status == AttendanceStatus.Incomplete
                    {
                        att.Status = AttendanceStatus.Present;
                    }
                }
            }

            await _db.SaveChangesAsync();
            return Ok(new { message = "Correction request approved successfully." });
        }

        [HttpPut("{id:int}/reject")]
        public async Task<IActionResult> Reject(int id, [FromBody] ReviewCorrectionRequestDto? dto = null)
        {
            var request = await _db.AttendanceCorrectionRequests.FindAsync(id);
            if (request == null)
                return NotFound(new { message = "Correction request not found." });

            if (request.Status != CorrectionRequestStatus.Pending)
                return BadRequest(new { message = "Only pending requests can be rejected." });

            request.Status = CorrectionRequestStatus.Rejected;
            request.AdminRemark = dto?.AdminRemark?.Trim() ?? "Rejected by admin";

            await _db.SaveChangesAsync();
            return Ok(new { message = "Correction request rejected successfully." });
        }


    }
}
