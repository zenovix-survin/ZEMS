using BiometricSystem.Biometric.Application.DTOs;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface IShiftService
    {
        Task<List<ShiftResponseDto>> GetAllAsync();

        Task<ShiftResponseDto?> GetByIdAsync(int id);

        Task<ShiftResponseDto> CreateAsync(CreateShiftDto dto);

        Task<bool> UpdateAsync(int id, CreateShiftDto dto);

        Task<bool> DeactivateAsync(int id);

    }
}
