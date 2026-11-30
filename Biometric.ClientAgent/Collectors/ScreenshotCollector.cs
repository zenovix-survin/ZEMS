using System.Drawing;
using System.Drawing.Imaging;
using Biometric.ClientAgent.Models;
using Microsoft.Extensions.Logging;

namespace Biometric.ClientAgent.Collectors;

/// <summary>
/// Captures the primary screen on a configurable interval and writes
/// a compressed JPEG to a local staging directory for the uploader to pick up.
///
/// Design decisions:
///  • Interval is CONFIGURABLE, not hard-coded (default 5 min, not 5 sec).
///  • Captures are staged locally first. If the network is unavailable the
///    uploader retries without losing screenshots.
///  • JPEG quality is configurable to trade file size vs. fidelity.
///  • Capture is skipped when the session is locked (GetForegroundWindow == 0).
/// </summary>
public sealed class ScreenshotCollector : IDisposable
{
    private readonly ClientAgentConfig _config;
    private readonly string _stagingDirectory;
    private readonly ILogger<ScreenshotCollector> _logger;
    private readonly PeriodicTimer _timer;
    private bool _disposed;

    /// <summary>
    /// Raised each time a screenshot is staged and ready to upload.
    /// Payload is the full path to the JPEG file.
    /// </summary>
    public event Action<string, DateTime>? ScreenshotReady;

    public ScreenshotCollector(
        ClientAgentConfig config,
        string stagingDirectory,
        ILogger<ScreenshotCollector> logger)
    {
        _config = config;
        _stagingDirectory = stagingDirectory;
        _logger = logger;
        _timer = new PeriodicTimer(
            TimeSpan.FromSeconds(config.ScreenshotIntervalSeconds > 0
                ? config.ScreenshotIntervalSeconds
                : int.MaxValue)); // Disabled when interval == 0
    }

    public async Task RunAsync(CancellationToken ct)
    {
        if (_config.ScreenshotIntervalSeconds <= 0)
        {
            _logger.LogInformation("ScreenshotCollector: disabled (interval = 0).");
            return;
        }

        _logger.LogInformation(
            "ScreenshotCollector started. Interval={Interval}s Quality={Quality}",
            _config.ScreenshotIntervalSeconds,
            _config.ScreenshotJpegQuality);

        Directory.CreateDirectory(_stagingDirectory);

        while (!ct.IsCancellationRequested && await _timer.WaitForNextTickAsync(ct))
        {
            try
            {
                await CaptureAsync(ct);
            }
            catch (OperationCanceledException) { break; }
            catch (Exception ex)
            {
                _logger.LogWarning(ex, "ScreenshotCollector: capture failed");
            }
        }

        _logger.LogInformation("ScreenshotCollector stopped.");
    }

    // ─────────────────────────────────────────────────────────────────────────
    // Capture
    // ─────────────────────────────────────────────────────────────────────────

    private Task CaptureAsync(CancellationToken ct)
    {
        // Skip if the desktop is locked (foreground window is zero).
        var hWnd = Native.NativeMethods.GetForegroundWindow();
        if (hWnd == IntPtr.Zero)
        {
            _logger.LogDebug("ScreenshotCollector: skipping capture — desktop locked or no foreground window.");
            return Task.CompletedTask;
        }

        var capturedAtUtc = DateTime.UtcNow;

        // Capture on a thread-pool thread so we don't block the timer loop.
        return Task.Run(() =>
        {
            var width = Native.NativeMethods.GetSystemMetrics(Native.NativeMethods.SM_CXSCREEN);
            var height = Native.NativeMethods.GetSystemMetrics(Native.NativeMethods.SM_CYSCREEN);

            using var bmp = new Bitmap(width, height, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
            using var gfx = Graphics.FromImage(bmp);
            gfx.CopyFromScreen(0, 0, 0, 0, new Size(width, height), CopyPixelOperation.SourceCopy);

            // Build a filename that sorts chronologically.
            var fileName = $"{capturedAtUtc:yyyyMMdd_HHmmss_fff}.jpg";
            var filePath = Path.Combine(_stagingDirectory, fileName);

            // Encode as JPEG at the configured quality.
            var encoderParams = new EncoderParameters(1);
            encoderParams.Param[0] = new EncoderParameter(
                Encoder.Quality,
                (long)Math.Clamp(_config.ScreenshotJpegQuality, 1, 100));

            var jpegCodec = GetJpegCodec();
            if (jpegCodec == null)
            {
                _logger.LogError("ScreenshotCollector: JPEG codec not found.");
                return;
            }

            bmp.Save(filePath, jpegCodec, encoderParams);

            _logger.LogDebug(
                "Screenshot captured: {File} ({W}x{H})",
                fileName, width, height);

            // Notify the uploader.
            ScreenshotReady?.Invoke(filePath, capturedAtUtc);

        }, ct);
    }

    private static ImageCodecInfo? GetJpegCodec() =>
        ImageCodecInfo.GetImageEncoders()
            .FirstOrDefault(c => c.MimeType == "image/jpeg");

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _timer.Dispose();
    }
}
