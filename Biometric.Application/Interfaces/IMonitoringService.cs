using static BiometricSystem.Biometric.Application.DTOs.MonitoringDto;

namespace BiometricSystem.Biometric.Application.Interfaces
{
    public interface IMonitoringService
    {
        Task<RegisterComputerResponseDto?> RegisterComputerAsync(
           RegisterComputerRequestDto request);
        Task<DeviceTokenRefreshResponseDto?> RefreshDeviceTokenAsync(string deviceToken);

        Task<bool> HeartbeatAsync(
            string deviceToken,
            ComputerHeartbeatDto request);

        Task<ClientStatusDto?> UpdateClientStatusAsync(
            string deviceToken, string windowsUserName,
            ClientStatusDto request);

        Task<bool> ReassignDeviceAsync(int deviceId, ReassignDeviceRequestDto request);
        Task<MonitoringConfigDto?> GetDeviceMonitoringConfigAsync(string deviceToken);
        Task<EmployeeActivityBatchResultDto?> SaveActivitiesAsync(
     string deviceToken, string windowsUserName, EmployeeActivityBatchDto request);

        Task<bool> SaveScreenshotAsync(string deviceToken, string windowsUserName, UploadScreenshotFormDto request);
        Task<List<EmployeeScreenshotResponseDto>> GetEmployeeScreenshotsAsync(int employeeId, DateTime date);
        Task<(Stream? FileStream, string? ContentType)?> GetScreenshotFileAsync(int screenshotId);

        Task<List<ProductivityRuleDto>> GetProductivityRulesAsync();
        Task<ProductivityRuleDto> CreateProductivityRuleAsync(ProductivityRuleDto request);
        Task<ProductivityRuleDto?> UpdateProductivityRuleAsync(int id, ProductivityRuleDto request);
        Task<bool> DeleteProductivityRuleAsync(int id);

        Task<EnrollComputerResponseDto?> EnrollComputerAsync(EnrollComputerRequestDto request);

        // ── Performance / analytics ──────────────────────────────────────────────
        Task<EmployeePerformanceSummaryDto> GetEmployeeShiftPerformanceAsync(int employeeId, DateTime date);
        Task<EmployeeMonitoringDashboardDto> GetEmployeeDashboardAsync(int employeeId, DateTime from, DateTime to);

        // ── Activity log (admin read) ────────────────────────────────────────────
        Task<List<EmployeeActivityLogDto>> GetEmployeeActivitiesAsync(int employeeId, DateTime date);

        // ── Timeline ─────────────────────────────────────────────────────────────
        Task<EmployeeTimelineDto> GetEmployeeTimelineAsync(int employeeId, DateTime date);

        // ── Usage summary ────────────────────────────────────────────────────────
        Task<EmployeeUsageSummaryDto> GetEmployeeUsageSummaryAsync(int employeeId, DateTime date);

        // ── Devices ──────────────────────────────────────────────────────────────
        Task<List<ComputerDeviceDto>> GetDevicesAsync();
        Task<bool> DeactivateDeviceAsync(int deviceId);

        // ── Monitoring config ────────────────────────────────────────────────────
        Task<MonitoringConfigDto> GetMonitoringConfigAsync(int? deviceId);
        Task<MonitoringConfigDto> UpsertMonitoringConfigAsync(MonitoringConfigDto request);
    }
}
