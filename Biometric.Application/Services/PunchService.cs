using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Application.Services
{
    public class PunchService : IPunchService
    {
        private readonly AppDbContext _db;
        private readonly IAttendanceProcessor _attendanceProcessor;

        public PunchService(AppDbContext db, IAttendanceProcessor attendanceProcessor)
        {
            _db = db;
            _attendanceProcessor = attendanceProcessor;
        }

        public async Task<PunchResponseDto> CreateAsync(CreatePunchDto dto)
        {
            var employee = await _db.Employees
                .Include(e => e.Shift)
                .FirstOrDefaultAsync(e => e.Id == dto.EmployeeId && e.IsActive);//finding active employee of shift

            if (employee == null)
                throw new InvalidOperationException("Active employee not found.");

            if (dto.PunchTimeUtc == default)
                throw new InvalidOperationException("Punch time is required.");

            var punch = new PunchRecords
            {
                EmployeeId = dto.EmployeeId,
                DeviceId = dto.DeviceId,
                DeviceUserId = dto.DeviceUserId,
                PunchTime = DateTime.SpecifyKind(dto.PunchTimeUtc, DateTimeKind.Utc),
                PunchType = dto.PunchType
            };

            _db.PunchRecord.Add(punch);
            await _db.SaveChangesAsync();

            var istTime = ShiftHelper.ToIst(punch.PunchTime);
            var shift = employee.Shift;
            var attendanceDate = ShiftHelper.GetAttendanceDate(istTime, shift);
            var calendarDate = DateOnly.FromDateTime(istTime);

            await _attendanceProcessor.ProcessDayAsync(
                punch.EmployeeId,
                attendanceDate);

            if (attendanceDate != calendarDate)
            {
                // Refresh the calendar day so any old in-progress records on that day are properly updated/cleaned up
                await _attendanceProcessor.ProcessDayAsync(
                    punch.EmployeeId,
                    calendarDate);
            }

            return new PunchResponseDto
            {
                Id = punch.Id,
                EmployeeId = punch.EmployeeId,
                Date = attendanceDate,
                PunchTime = istTime,
                PunchTimeUtc = punch.PunchTime,
                Time = istTime.ToString("hh:mm tt"),
                PunchType = punch.PunchType
            };
        }

        public async Task<List<PunchResponseDto>> GetByEmployeeAsync(int employeeId, DateOnly? date = null)
        {
            var employee = await _db.Employees
                .Include(e => e.Shift)
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == employeeId);

            var shift = employee?.Shift;

            var query = _db.PunchRecord
                .AsNoTracking()
                .Where(p => p.EmployeeId == employeeId);

            if (date.HasValue)
            {
                var (startIst, endIst) = ShiftHelper.GetShiftPunchWindowIst(date.Value, shift);
                var startUtc = ShiftHelper.ToUtc(startIst);
                var endUtc = ShiftHelper.ToUtc(endIst);

                query = query.Where(p => p.PunchTime >= startUtc && p.PunchTime < endUtc);
            }

            var punches = await query
                .OrderByDescending(p => p.PunchTime)
                .ToListAsync();

            return punches.Select(p =>
            {
                var istTime = ShiftHelper.ToIst(p.PunchTime);
                var attDate = ShiftHelper.GetAttendanceDate(istTime, shift);
                return new PunchResponseDto
                {
                    Id = p.Id,
                    EmployeeId = p.EmployeeId,
                    Date = attDate,
                    PunchTime = istTime,
                    PunchTimeUtc = p.PunchTime,
                    Time = istTime.ToString("hh:mm tt"),
                    PunchType = p.PunchType
                };
            }).ToList();
        }
    }
}
