namespace BiometricSystem.Biometric.Application.DTOs
{
    public class LiveScreenDto
    {
        public enum LiveScreenSessionStatus
        {
            Requested,
            Connecting,
            Active,
            Stopping,
            Stopped,
            Expired,
            Disconnected,
            Unauthorized,
            Failed
        }

        public sealed class StartLiveScreenRequestDto
        {
            public int EmployeeId { get; set; }

            public int MonitorIndex { get; set; }

            public int FramesPerSecond { get; set; } = 5;
        }

        public sealed class LiveScreenSessionDto
        {
            public Guid SessionId { get; set; }

            public int EmployeeId { get; set; }

            public int DeviceId { get; set; }

            public string AdministratorId { get; set; } = "";

            public int MonitorIndex { get; set; }

            public int FramesPerSecond { get; set; }

            public LiveScreenSessionStatus Status { get; set; }

            public DateTime CreatedAtUtc { get; set; }

            public DateTime ExpiresAtUtc { get; set; }

            public DateTime? EndedAtUtc { get; set; }
        }

        public sealed class LiveScreenEmployeeDto
        {
            public int EmployeeId { get; set; }

            public string EmployeeName { get; set; } = "";

            public int DeviceId { get; set; }

            public string MachineName { get; set; } = "";

            public bool IsDeviceOnline { get; set; }
            public bool IsDeviceConnected { get; set; }
            public bool IsClientAgentOnline { get; set; }

            public int MappingId { get; set; }
            public bool SharingAuthorized { get; set; }
            public bool IsLiveViewAvailable { get; set; }
            public bool IsLocked { get; set; }
            public List<LiveScreenMonitorDto> Monitors { get; set; } = new();
        }

        public sealed class LiveScreenMonitorDto
        {
            public int MonitorIndex { get; set; }

            public string Name { get; set; } = "";

            public int Width { get; set; }

            public int Height { get; set; }

            public bool IsPrimary { get; set; }
        }

        public sealed class MediaAuthorizationRequestDto
        {
            public string? User { get; set; }

            public string? Password { get; set; }

            public string? Token { get; set; }

            public string? Ip { get; set; }

            public string? Action { get; set; }

            public string? Path { get; set; }

            public string? Protocol { get; set; }

            public string? Id { get; set; }

            public string? Query { get; set; }
        }

        public sealed record MediaAccessGrantDto(
            string Token,
            string Path,
            string Action,
            DateTime ExpiresAtUtc
        );
    }
}
