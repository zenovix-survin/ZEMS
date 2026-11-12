using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface IAttendanceProcessor
    {
        Task ProcessDayAsync(int employeeId, DateOnly date);

        Task ProcessDateRangeAsync(int employeeId, DateOnly from, DateOnly to);
        Task ProcessAllActiveEmployeesAsync(DateOnly? targetDate = null);
        Task<(List<AttendanceResponseDto> Items, int TotalCount)> GetAsync(
           DateOnly from, DateOnly to, int? employeeId, string? department, AttendanceStatus? status, int page, int pageSize);
    }
}