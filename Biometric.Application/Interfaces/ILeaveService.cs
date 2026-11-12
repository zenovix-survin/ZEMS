using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Domain.Enums;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface ILeaveService
    {
        // employee operations
        Task<LeaveResponseDto> ApplyLeaveAsync(int employeeId, ApplyLeaveDto dto);
        Task<List<LeaveResponseDto>> GetMyLeaveAsync(int employeeId);
        Task<List<LeaveBalanceResDto>> GetMyLeaveBalanceAsync(int employeeId, int? year = null);
        Task<bool> CancelLeaveAsync(int leaveId, int employeeId);

        //admin op
        Task<List<LeaveResponseDto>> GetAllRequestsAsync(LeaveStatus? status = null, int? employeeId = null);
        Task<bool> ApproveLeaveAsync(int leaveId, int? reviewerEmployeeId = null, string? remark = null);
        Task<bool> RejectLeaveAsync(int leaveId, int? reviewerEmployeeId = null, string? reason = null);
        Task CreditMonthlyLeaveAsync(int year, int month);
        Task<LeaveBalanceResDto> AdminAddLeaveAsync(AdminAddLeaveDto dto);
    }
}
