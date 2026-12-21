namespace BiometricSystem.Biometric.Api.Configuration;

public sealed class LiveScreenOptions
{
    public string MediaPublicBaseUrl { get; set; } = "http://127.0.0.1:8889";
    public string MediaControlBaseUrl { get; set; } = "http://127.0.0.1:9997";
    public int PolicyVersion { get; set; } = 1;

    public bool Enabled { get; set; } = false;

    public int MaxConcurrentStreams { get; set; } = 3;
    public bool EnableSessionRequests { get; set; } = false;

    public int MaxConcurrentViewers { get; set; } = 3;

    public int DefaultFramesPerSecond { get; set; } = 5;

    public int MaxFramesPerSecond { get; set; } = 10;

    public int MaxWidth { get; set; } = 1920;

    public int MaxHeight { get; set; } = 1080;

    public int JpegQuality { get; set; } = 75;

    public int SessionDurationMinutes { get; set; } = 5;

    public int MaxFrameSizeBytes { get; set; } = 524288;
}