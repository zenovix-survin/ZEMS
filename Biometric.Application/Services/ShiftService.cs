
using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Application.Services
{
    public class ShiftService : IShiftService
    {
        private readonly AppDbContext _context;

        public ShiftService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<ShiftResponseDto>> GetAllAsync()
        {
            return await _context.Shifts
                .AsNoTracking()
                .Select(s => new ShiftResponseDto
                {
                    Id = s.Id,
                    Name = s.Name,
                    StartTime = s.StartTime,
                    EndTime = s.EndTime,
                    GraceMinutes = s.GraceMinutes,
                    FullDayMinHours = s.FullDayMinHours,
                    HalfDayMinHours = s.HalfDayMinHours,
                    WeeklyOffDays = s.WeeklyOffDays,
                    IsActive = s.IsActive
                })
                .ToListAsync();
        }

        public async Task<ShiftResponseDto?> GetByIdAsync(int id)
        {
            return await _context.Shifts
                .AsNoTracking()
                .Where(s => s.Id == id)
                .Select(s => new ShiftResponseDto
                {
                    Id = s.Id,
                    Name = s.Name,
                    StartTime = s.StartTime,
                    EndTime = s.EndTime,
                    GraceMinutes = s.GraceMinutes,
                    FullDayMinHours = s.FullDayMinHours,
                    HalfDayMinHours = s.HalfDayMinHours,
                    WeeklyOffDays = s.WeeklyOffDays,
                    IsActive = s.IsActive
                })
                .FirstOrDefaultAsync();
        }

        public async Task<ShiftResponseDto> CreateAsync(CreateShiftDto dto)
        {
            ValidateShift(
                dto.Name,
                dto.StartTime,
                dto.EndTime,
                dto.FullDayMinHours,
                dto.HalfDayMinHours,
                dto.WeeklyOffDays);

            var shift = new Shift
            {
                Name = dto.Name.Trim(),
                StartTime = dto.StartTime,
                EndTime = dto.EndTime,
                GraceMinutes = dto.GraceMinutes,
                FullDayMinHours = dto.FullDayMinHours,
                HalfDayMinHours = dto.HalfDayMinHours,
                WeeklyOffDays = dto.WeeklyOffDays.Trim(),
                IsActive = true
            };

            _context.Shifts.Add(shift);
            await _context.SaveChangesAsync();

            return (await GetByIdAsync(shift.Id))!;
        }

        public async Task<bool> UpdateAsync(int id, CreateShiftDto dto)
        {
            var shift = await _context.Shifts.FindAsync(id);

            if (shift is null)
                return false;

            ValidateShift(
                dto.Name,
                dto.StartTime,
                dto.EndTime,
                dto.FullDayMinHours,
                dto.HalfDayMinHours,
                dto.WeeklyOffDays);

            shift.Name = dto.Name.Trim();
            shift.StartTime = dto.StartTime;
            shift.EndTime = dto.EndTime;
            shift.GraceMinutes = dto.GraceMinutes;
            shift.FullDayMinHours = dto.FullDayMinHours;
            shift.HalfDayMinHours = dto.HalfDayMinHours;
            shift.WeeklyOffDays = dto.WeeklyOffDays.Trim();
            shift.IsActive = dto.IsActive;

            await _context.SaveChangesAsync();
            return true;
        }
        public async Task<bool> DeactivateAsync(int id)
        {
            var shift = await _context.Shifts.FindAsync(id);

            if (shift is null)
                return false;

            if (await _context.Employees.AnyAsync(
                e => e.ShiftId == id && e.IsActive))
            {
                throw new InvalidOperationException(
                    "This shift is assigned to an active employee. Reassign the employee before deactivating the shift.");
            }

            shift.IsActive = false;
            await _context.SaveChangesAsync();

            return true;
        }

        private static void ValidateShift(
            string name,
            TimeOnly startTime,
            TimeOnly endTime,
            double fullDayMinHours,
            double halfDayMinHours,
            string weeklyOffDays)
        {
            if (string.IsNullOrWhiteSpace(name))
                throw new ArgumentException("Shift name is required.");

            if (startTime == endTime)
                throw new ArgumentException(
                    "Shift start and end times cannot be the same.");

            if (halfDayMinHours >= fullDayMinHours)
                throw new ArgumentException(
                    "Half-day hours must be less than full-day hours.");

            if (string.IsNullOrWhiteSpace(weeklyOffDays))
                throw new ArgumentException(
                    "Weekly off days are required.");
        }
    }
}
