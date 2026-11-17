using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Application.Services;
using BiometricSystem.Biometric.Domain.Entities;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class MyAttendanceController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IHostEnvironment _env;
        private readonly IAttendanceProcessor _attendanceProcessor;
        private readonly IDocumentService _documentService;

        public MyAttendanceController(
            AppDbContext db,
            IHostEnvironment env,
            IAttendanceProcessor attendanceProcessor,
            IDocumentService documentService)
        {
            _db = db;
            _env = env;
            _attendanceProcessor = attendanceProcessor;
            _documentService = documentService;
        }

        private int? GetCurrentEmployeeId(int? testEmployeeId = null)
        {
          
            var claim = User.FindFirst("employee_id")?.Value;
            if (!string.IsNullOrEmpty(claim) && int.TryParse(claim, out var empId) && empId > 0)
            {
                return empId;
            }

            return null;
        }

        // 1. Date-wise attendance records with worked hours and break times
        [HttpGet("attendance")]
        public async Task<IActionResult> GetMyAttendance(
            [FromQuery] DateOnly? from,
            [FromQuery] DateOnly? to,
            [FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
            {
                return Unauthorized(new
                {
                    message = "Employee ID not associated with current account. Please log in via /api/auth/login or provide a valid Bearer token."
                });
            }

            var startDate = from ?? DateOnly.FromDateTime(DateTime.UtcNow.AddDays(-30));
            var endDate = to ?? DateOnly.FromDateTime(DateTime.UtcNow);

            // Automatically reprocess attendance for the period so overnight shifts and punch updates are immediately reflected
            await _attendanceProcessor.ProcessDateRangeAsync(empId.Value, startDate, endDate);

            // Clean up any empty in-progress ghost records
            var ghostRecords = await _db.DailyAttendances
                .Where(a => a.EmployeeId == empId.Value && a.Date >= startDate && a.Date <= endDate && !a.FirstIn.HasValue && !a.LastOut.HasValue && a.WorkedMinutes == 0 && (a.Status == AttendanceStatus.Present || a.Status == AttendanceStatus.HalfDay))
                .ToListAsync();

            if (ghostRecords.Count > 0)
            {
                _db.DailyAttendances.RemoveRange(ghostRecords);
                await _db.SaveChangesAsync();
            }

            var attendanceRecords = await _db.DailyAttendances
                .AsNoTracking()
                .Where(a => a.EmployeeId == empId.Value && a.Date >= startDate && a.Date <= endDate)
                .OrderByDescending(a => a.Date)
                .ToListAsync();

            // Load correction requests for the period in one query
            var correctionRequests = await _db.AttendanceCorrectionRequests
                .AsNoTracking()
                .Where(r => r.EmployeeId == empId.Value && r.Date >= startDate && r.Date <= endDate)
                .ToListAsync();

            var correctionLookup = correctionRequests
                .GroupBy(r => r.Date)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.RaisedAtUtc).First());

            var records = attendanceRecords.Select(a =>
            {
                correctionLookup.TryGetValue(a.Date, out var corrReq);
                return new
                {
                    a.Date,
                    FirstIn = a.FirstIn.HasValue ? ToIst(a.FirstIn.Value).ToString("hh:mm tt") : null,
                    LastOut = a.LastOut.HasValue ? ToIst(a.LastOut.Value).ToString("hh:mm tt") : null,
                    WorkedHours = Math.Round(a.WorkedMinutes / 60.0, 2),
                    BreakHours = Math.Round(a.BreakMinutes / 60.0, 2),
                    WorkedMinutes = a.WorkedMinutes,
                    BreakMinutes = a.BreakMinutes,
                    Status = a.Status.ToString(),
                    a.IsLate,
                    a.LateMinutes,
                    a.IsEarlyExit,
                    a.DeductedLeaveType,
                    a.DeductedDays,
                    CorrectionRequest = corrReq == null ? null : new
                    {
                        corrReq.Id,
                        corrReq.Reason,
                        corrReq.AdminRemark,
                        Status = corrReq.Status.ToString(),
                        corrReq.RaisedAtUtc
                    }
                };
            }).ToList();

            return Ok(records);
        }

        // 2. View employee's own profile
        [HttpGet("profile")]
        public async Task<IActionResult> GetMyProfile([FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
            {
                return Unauthorized(new
                {
                    message = "Employee ID not associated with current account. Please log in via /api/auth/login or provide a valid Bearer token."
                });
            }

            var employee = await _db.Employees
                .Include(e => e.Shift)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == empId.Value);

            if (employee == null) return NotFound(new { message = "Employee profile not found." });

            return Ok(new
            {
                employee.Id,
                employee.EmployeeCode,
                employee.FullName,
                employee.Email,
                employee.PhoneNumber,
                employee.Department,
                employee.Designation,
                employee.JoinDate,
                employee.Address,
                employee.EmergencyContactNumber,
                employee.EmergencyContactName,
                employee.BloodGroup,
                Shift = employee.Shift?.Name
            });
        }

        // 3. Update employee's own profile
        [HttpPut("profile")]
        [Consumes("application/json", "multipart/form-data")]
        public async Task<IActionResult> UpdateMyProfile(
            [FromForm] UpdateMyProfileDto dto,
            [FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
            {
                return Unauthorized(new
                {
                    message = "Employee ID not associated with current account. Please log in via /api/auth/login or provide a valid Bearer token."
                });
            }

            var employee = await _db.Employees.FindAsync(empId.Value);
            if (employee == null) return NotFound(new { message = "Employee profile not found." });

            if (!string.IsNullOrWhiteSpace(dto.FullName))
            {
                employee.FullName = dto.FullName.Trim();
            }

            // Allow employees to update safe contact fields only
            employee.PhoneNumber = dto.PhoneNumber?.Trim();
            employee.Email = dto.Email?.Trim();

            if (!string.IsNullOrWhiteSpace(dto.Address))
                employee.Address = dto.Address.Trim();
            if (!string.IsNullOrWhiteSpace(dto.EmergencyContactNumber))
                employee.EmergencyContactNumber = dto.EmergencyContactNumber.Trim();
            if (!string.IsNullOrWhiteSpace(dto.EmergencyContactName))
                employee.EmergencyContactName = dto.EmergencyContactName.Trim();
            if (!string.IsNullOrWhiteSpace(dto.BloodGroup))
                employee.BloodGroup = dto.BloodGroup.Trim();

            // Handle document uploads if files are attached
            if (dto.Documents != null && dto.Documents.Count > 0)
            {
                if (dto.DocumentTypeIds == null || dto.DocumentTypeIds.Count != dto.Documents.Count)
                {
                    return BadRequest(new { message = "Each uploaded document must have a corresponding document type ID." });
                }

                try
                {
                    await _documentService.UploadProfileDocumentsAsync(
                        empId.Value,
                        dto.Documents,
                        dto.DocumentTypeIds);
                }
                catch (ArgumentException ex)
                {
                    return BadRequest(new { message = ex.Message });
                }
                catch (InvalidOperationException ex)
                {
                    return Conflict(new { message = ex.Message });
                }
            }

            await _db.SaveChangesAsync();
            return NoContent();
        }

        private static DateTime ToIst(DateTime utcDateTime)
        {
            return ShiftHelper.ToIst(utcDateTime);
        }

        [HttpGet("punch-logs")]
        public async Task<IActionResult> GetPunchLogs(
            [FromQuery] DateOnly? date = null,
            [FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
            {
                return Unauthorized(new
                {
                    message = "Employee ID not associated with current account. Please log in via /api/auth/login or provide a valid Bearer token."
                });
            }

            var employee = await _db.Employees.Include(e => e.Shift).FirstOrDefaultAsync(e => e.Id == empId.Value);
            if (employee == null) return NotFound(new { message = "Employee not found." });

            var istZone = ShiftHelper.IstZone;
            var nowIst = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, istZone);
            var targetDate = (date.HasValue && date.Value != default) ? date.Value : DateOnly.FromDateTime(nowIst);

            var shift = employee.Shift;

            var (startIst, endIst) = ShiftHelper.GetShiftPunchWindowIst(targetDate, shift);

            var windowStartUtc = ShiftHelper.ToUtc(startIst);
            var windowEndUtc = ShiftHelper.ToUtc(endIst);

            var punchesList = await _db.PunchRecord
                .Where(p => p.EmployeeId == empId.Value && p.PunchTime >= windowStartUtc && p.PunchTime < windowEndUtc)
                .OrderBy(p => p.PunchTime)
                .ToListAsync();

            var rawPunches = punchesList.Select(p =>
            {
                var localIst = ShiftHelper.ToIst(p.PunchTime);
                var attDate = ShiftHelper.GetAttendanceDate(localIst, shift);
                return new
                {
                    p.Id,
                    p.EmployeeId,
                    Date = attDate.ToString("yyyy-MM-dd"),
                    PunchTime = localIst.ToString("yyyy-MM-ddTHH:mm:ss"),
                    PunchTimeUtc = p.PunchTime,
                    Time = localIst.ToString("hh:mm tt"),
                    p.PunchType
                };
            }).ToList();

            return Ok(new
            {
                Date = targetDate.ToString("yyyy-MM-dd"),
                Punches = rawPunches
            });
        }

        // Raise a correction request for a specific date
        [HttpPost("correction-request/{date}")]
        public async Task<IActionResult> RaiseCorrectionRequest(
            DateOnly date,
            [FromBody] RaiseCorrectionRequestDto dto,
            [FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
                return Unauthorized(new { message = "Employee ID not associated with current account." });

            if (string.IsNullOrWhiteSpace(dto.Reason))
                return BadRequest(new { message = "Reason is required." });

            // Check if already raised for this date
            var existing = await _db.AttendanceCorrectionRequests
                .FirstOrDefaultAsync(r => r.EmployeeId == empId.Value && r.Date == date);

            if (existing != null && existing.Status == CorrectionRequestStatus.Pending)
                return Conflict(new { message = "A correction request for this date is already pending." });

            var attendance = await _db.DailyAttendances
                .AsNoTracking()
                .FirstOrDefaultAsync(a => a.EmployeeId == empId.Value && a.Date == date);

            // Only allow correction request for days with issues (OnLeave, MissingPunch, Incomplete, HalfDay)
            if (attendance == null)
                return NotFound(new { message = "No attendance record found for this date." });

            var allowedStatuses = new[]
            {
                AttendanceStatus.OnLeave,
                AttendanceStatus.MissingPunch,
                //AttendanceStatus.Incomplete,
                AttendanceStatus.HalfDay
            };

            if (!allowedStatuses.Contains(attendance.Status))
                return BadRequest(new { message = $"Correction requests can only be raised for days with status: {string.Join(", ", allowedStatuses)}." });

            var request = new AttendanceCorrectionRequest
            {
                EmployeeId = empId.Value,
                Date = date,
                DailyAttendanceId = attendance.Id,
                Reason = dto.Reason.Trim(),
                Status = CorrectionRequestStatus.Pending,
                RaisedAtUtc = DateTime.UtcNow
            };

            _db.AttendanceCorrectionRequests.Add(request);
            await _db.SaveChangesAsync();

            return Ok(new
            {
                request.Id,
                request.Date,
                request.Reason,
                Status = request.Status.ToString(),
                request.RaisedAtUtc
            });
        }

        // Get my correction requests
        [HttpGet("correction-requests")]
        public async Task<IActionResult> GetMyCorrectionRequests([FromQuery] int? testEmployeeId = null)
        {
            var empId = GetCurrentEmployeeId(testEmployeeId);
            if (!empId.HasValue)
                return Unauthorized(new { message = "Employee ID not associated with current account." });

            var requests = await _db.AttendanceCorrectionRequests
                .AsNoTracking()
                .Where(r => r.EmployeeId == empId.Value)
                .OrderByDescending(r => r.Date)
                .Select(r => new
                {
                    r.Id,
                    r.Date,
                    r.DailyAttendanceId,
                    r.Reason,
                    r.AdminRemark,
                    Status = r.Status.ToString(),
                    r.RaisedAtUtc
                })
                .ToListAsync();

            return Ok(requests);
        }
    }
}
