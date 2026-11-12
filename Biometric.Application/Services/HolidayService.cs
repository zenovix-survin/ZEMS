using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Application.Services
{
    public class HolidayService : IHolidayService
    {
        private readonly AppDbContext _context;

        public HolidayService(AppDbContext context)
        {
            _context = context;
        }

        public async Task<List<HolidayResponseDto>> GetHolidaysAsync(
            int? year = null)
        {
            var query = _context.Holidays.AsQueryable();

            if (year.HasValue)
            {
                query = query.Where(h => h.Date.Year == year.Value);
            }

            return await query
                .OrderBy(h => h.Date)
                .Select(h => new HolidayResponseDto
                {
                    Id = h.Id,
                    Title = h.Title,
                    Date = h.Date,
                    Day = h.Date.DayOfWeek.ToString(),
                    Type = h.Type
                })
                .ToListAsync();
        }

        public async Task<HolidayResponseDto> CreateHolidayAsync(Holiday holiday)
        {
            var exists = await _context.Holidays
                .AnyAsync(h => h.Date == holiday.Date);

            if (exists)
                throw new InvalidOperationException(
                    "A holiday already exists on this date.");

            _context.Holidays.Add(holiday);
            await _context.SaveChangesAsync();

            return new HolidayResponseDto
            {
                Id = holiday.Id,
                Title = holiday.Title,
                Date = holiday.Date,
                Day = holiday.Date.DayOfWeek.ToString(),
                Type = holiday.Type
            };
        }
    }
}
