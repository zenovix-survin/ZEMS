namespace BiometricSystem.Biometric.Application.DTOs
{
    public class MonitoringDto
    {
        public class RegisterComputerRequestDto
        {
            public string EnrollmentToken { get; set; } = string.Empty;
            public string MachineName { get; set; } = string.Empty;
            public string MacAddress { get; set; } = string.Empty;
            public string OperatingSystem { get; set; } = string.Empty;
            public string AgentVersion { get; set; } = string.Empty;
        }

        public class RegisterComputerResponseDto
        {
            //public int Id { get; set; }
            //public string MachineName { get; set; } = string.Empty;
            //public string MacAddress { get; set; } = string.Empty;
            //public string OperatingSystem { get; set; } = string.Empty;
            //public bool IsActive { get; set; }
            //public DateTime? LastHeartbeatUtc { get; set; }
            //public int? AssignedEmployeeId { get; set; }
            //public string? AssignedEmployeeName { get; set; }

            public int ComputerDeviceId { get; set; }
            public int EmployeeId { get; set; }
            public string EmployeeCode { get; set; } = string.Empty;
            public string WindowsUserName { get; set; } = string.Empty;
            public string DeviceAccessToken { get; set; } = string.Empty;
            public DateTime TokenExpiresAtUtc { get; set; }
        }
        public class ComputerHeartbeatDto
        {
            public string AgentVersion { get; set; } = string.Empty;
            public string WindowsUserName { get; set; } = string.Empty;
            public DateTime ReportedAtUtc { get; set; }
        }
        public class ClientStatusDto
        {
            public bool IsClientAgentRunning { get; set; }
            public string? ClientAgentVersion { get; set; }
            public string? WindowsUserName { get; set; }
            public DateTime? LastClientHeartbeatUtc { get; set; }
        }
        public class EmployeeActivityRequestDto
        {
            public Guid ClientEventId { get; set; }
            public string ActivityType { get; set; } = string.Empty;
            public string? ApplicationName { get; set; }
            public string? WindowTitle { get; set; }
            public string? WebsiteUrl { get; set; }
            public DateTime StartedAtUtc { get; set; }
            public DateTime? EndedAtUtc { get; set; }
        }
        public class UploadScreenshotFormDto
        {
            public DateTime CapturedAtUtc { get; set; }
            public IFormFile File { get; set; } = null!;
        }
        //public class EmployeeScreenshotRequestDto
        //{
        //    public DateTime CapturedAtUtc { get; set; }
        //    public IFormFile File { get; set; } = null!;
        //    public string StorageKey { get; set; } = string.Empty;
        //    public string ContentType { get; set; } = "image/jpeg";
        //    public long FileSizeBytes { get; set; }
        //}
        public class EmployeeScreenshotResponseDto
        {
            public int Id { get; set; }
            public int EmployeeId { get; set; }
            public int ComputerDeviceId { get; set; }
            public DateTime CapturedAtUtc { get; set; }
            public long FileSizeBytes { get; set; }
        }
        public class ProductivityRuleDto
        {
            public int Id { get; set; }
            public string RuleType { get; set; } = string.Empty;
            public string MatchValue { get; set; } = string.Empty;
            public string Classification { get; set; } = string.Empty;
            public int Priority { get; set; } = 1;
        }

        public class EmployeeActivityBatchDto
        {
            public int AcceptedCount { get; set; }
            public int DuplicateCount { get; set; }
            public int RejectedCount { get; set; }
            public List<EmployeeActivityRequestDto> Activities { get; set; } = new();
        }

        public class EmployeeActivityItemResultDto
        {
            public Guid ClientEventId { get; set; }
            public string Status { get; set; } = string.Empty;
            public string? ErrorMessage { get; set; }
        }
        public class EmployeeActivityBatchResultDto
        {
            public int AcceptedCount { get; set; }
            public int DuplicateCount { get; set; }
            public int RejectedCount { get; set; }

            public List<EmployeeActivityItemResultDto> Results { get; set; } = new();
        }
        public class ReassignDeviceRequestDto //for device assignment to actual windows user
        {
            public int EmployeeId { get; set; }
            public string WindowsUserName { get; set; } = string.Empty;
        }

        public class DeviceTokenRefreshResponseDto
        {
            public string DeviceAccessToken { get; set; } = string.Empty;
            public DateTime TokenExpiresAtUtc { get; set; }
        }
        public class EmployeeActivityResponseDto
        {
            public int Id { get; set; }
            public Guid ClientEventId { get; set; }//If the API is temporarily unavailable, it must retry the same event with the same ID—not generate a new one.
            public int EmployeeId { get; set; }
            public int ComputerDeviceId { get; set; }
            public string ActivityType { get; set; } = string.Empty;
            public string? ApplicationName { get; set; }
            public string? WindowTitle { get; set; }
            public string? WebsiteUrl { get; set; }
            public DateTime StartedAtUtc { get; set; }
            public DateTime? EndedAtUtc { get; set; }
            public int DurationSeconds { get; set; }
            public string ProductivityCategory { get; set; } = string.Empty;
        }
        public class EnrollComputerRequestDto
        {
            public int EmployeeId { get; set; }
            public string WindowsUserName { get; set; } = string.Empty;
        }

        public class EnrollComputerResponseDto
        {
            public int EnrollmentId { get; set; }
            public string EnrollmentToken { get; set; } = string.Empty;
            public DateTime ExpiresAtUtc { get; set; }
        }

        public class EmployeePerformanceSummaryDto
        {
            public int EmployeeId { get; set; }
            public DateTime Date { get; set; }
            public string ShiftStatus { get; set; } = "NotStarted"; //started, notstarted, completed, 
            public int TotalShiftSeconds { get; set; } = 28800;
            public int ProductiveSeconds { get; set; }
            public int UnproductiveSeconds { get; set; }
            public int NeutralSeconds { get; set; }
            public int IdleSeconds { get; set; }
            public int ActiveSeconds { get; set; }

            public int UnclassifiedSeconds { get; set; }

            public int TotalTrackedSeconds { get; set; }

            public int UnobservedSeconds { get; set; }

            public double ClassificationCoveragePercentage { get; set; }

            public double? ProductiveActivePercentage { get; set; }
            public double ProductivityScorePercentage { get; set; }
            public List<TopUsageItemDto> TopApplicationsAndWebsites { get; set; } = new();
        }

        public class TopUsageItemDto
        {
            public string Name { get; set; } = string.Empty;
            public string Type { get; set; } = string.Empty;// Application or Website
            public int DurationSeconds { get; set; }
        }

        public class EmployeeMonitoringDashboardDto
        {
            public int EmployeeId { get; set; }
            public string EmployeeName { get; set; } = string.Empty;
            public string EmployeeCode { get; set; } = string.Empty;
            public string Department { get; set; } = string.Empty;
            public string ShiftName { get; set; } = string.Empty;
            public DateTime FromDate { get; set; }
            public DateTime ToDate { get; set; }
            public List<EmployeePerformanceSummaryDto> DailyPerformance { get; set; } = new();
        }
        //dedicated usage section
        public class EmployeeUsageSummaryDto
        {
            public int EmployeeId { get; set; }
            public DateTime Date { get; set; }
            public List<TopUsageItemDto> Applications { get; set; } = new();
            public List<TopUsageItemDto> Websites { get; set; } = new();
        }
        public class EmployeeTimelineDto
        {
            public int EmployeeId { get; set; }
            public DateTime Date { get; set; }
            public List<EmployeeTimelineEventDto> Events { get; set; } = new();
        }
        public class EmployeeTimelineEventDto
        {
            public DateTime OccurredAtUtc { get; set; }
            public string EventType { get; set; } = string.Empty;
            public string Title { get; set; } = string.Empty;
            public string? Description { get; set; }
            public int? DurationSeconds { get; set; }
            public int? ScreenshotId { get; set; }
            public string? ApplicationName { get; set; }
            public string? WebsiteUrl { get; set; }
        }

        // ── Monitoring Configuration ─────────────────────────────────────────────
        public class MonitoringConfigDto
        {
            public int Id { get; set; }
            public int? ComputerDeviceId { get; set; }

            // Screenshot
            public int ScreenshotIntervalSeconds { get; set; } = 300;
            public int ScreenshotJpegQuality { get; set; } = 60;

            // Activity collection
            public int ActivityPollIntervalSeconds { get; set; } = 3;
            public int MinIntervalDurationSeconds { get; set; } = 5;
            public int IdleThresholdSeconds { get; set; } = 60;

            // Upload
            public int ActivityUploadIntervalSeconds { get; set; } = 60;
            public int ActivityUploadBatchSize { get; set; } = 100;

            // Privacy
            public bool ShowTrayIcon { get; set; } = false;
            public bool ShowStartupNotification { get; set; } = false;
        }

        // ── Device list ──────────────────────────────────────────────────────────
        public class ComputerDeviceDto
        {
            public int Id { get; set; }
            public string MachineName { get; set; } = string.Empty;
            public string MacAddress { get; set; } = string.Empty;
            public string OperatingSystem { get; set; } = string.Empty;
            public bool IsActive { get; set; }
            public DateTime RegisteredAtUtc { get; set; }
            public DateTime? LastHeartbeatUtc { get; set; }
            public DateTime? LastClientHeartbeatUtc { get; set; }
            public string? ClientAgentVersion { get; set; }
            public int? AssignedEmployeeId { get; set; }
            public string? AssignedEmployeeName { get; set; }
            public string? WindowsUserName { get; set; }
            public bool IsOnline => LastHeartbeatUtc.HasValue
                && (DateTime.UtcNow - LastHeartbeatUtc.Value).TotalMinutes < 5;
            public bool IsClientAgentOnline => LastClientHeartbeatUtc.HasValue
                && (DateTime.UtcNow - LastClientHeartbeatUtc.Value).TotalMinutes < 5;
        }

        // ── Activity log read ────────────────────────────────────────────────────
        public class EmployeeActivityLogDto
        {
            public int Id { get; set; }
            public string ActivityType { get; set; } = string.Empty;
            public string? ApplicationName { get; set; }
            public string? WindowTitle { get; set; }
            public string? WebsiteUrl { get; set; }
            public DateTime StartedAtUtc { get; set; }
            public DateTime? EndedAtUtc { get; set; }
            public int DurationSeconds { get; set; }
            public string ProductivityCategory { get; set; } = string.Empty;
        }
    }
}
