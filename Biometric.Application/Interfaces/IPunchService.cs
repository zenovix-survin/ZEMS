using BiometricSystem.Biometric.Application.DTOs;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface IPunchService
    {
        Task<PunchResponseDto> CreateAsync(CreatePunchDto dto);

        Task<List<PunchResponseDto>> GetByEmployeeAsync(int employeeId, DateOnly? date = null);
    }
}
