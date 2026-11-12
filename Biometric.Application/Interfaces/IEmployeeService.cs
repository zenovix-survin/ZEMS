using BiometricSystem.Biometric.Application.DTOs;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface IEmployeeService
    {
        Task<List<EmployeeResponseDto>> GetAllAsync();

        Task<EmployeeResponseDto?> GetByIdAsync(int id);
         //     return type                             input parameter
        Task<RegisterEmployeeResponseDto> CreateAsync(CreateEmployeeDto dto);

        Task<bool> UpdateAsync(int id, UpdateEmployeeDto dto);
    }
}