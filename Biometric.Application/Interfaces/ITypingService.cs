using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface ITypingService
    {
        Task<TypingProgressResponseDto> GetEmployeeProgressAsync(int employeeId);
        Task<List<TypingPassageDto>> GetPassagesForModeAsync(int employeeId, TypingMode mode);
        Task<TypingTestDto> StartTestAsync(int employeeId, int passageId);
        Task<TypingResultDto> SubmitTestAsync(int employeeId, SubmitTypingAttemptDto dto);
        Task<List<TypingAttemptDto>> GetEmployeeHistoryAsync(int employeeId, int page = 1, int pageSize = 20);
        Task<List<AdminTypingOverviewDto>> GetAdminOverviewAsync();
        Task<List<TypingAttemptDto>> GetEmployeeAttemptsForAdminAsync(int employeeId);
        //Task SeedDefaultPassagesAsync();
        Task<string> GenerateFinalTestPasswordAsync(int employeeId);
        Task<bool> VerifyFinalTestPasswordAsync(int employeeId, string password);
        Task<TypingTestDto> StartFinalTestWithPasswordAsync(
            int employeeId, int passageId, string password);
    }
}
