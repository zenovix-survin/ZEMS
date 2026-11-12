using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Domain.Entities;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface IHolidayService
    {
        Task<List<HolidayResponseDto>> GetHolidaysAsync(int? year = null);
        Task<HolidayResponseDto> CreateHolidayAsync(Holiday holiday);
    }
}
