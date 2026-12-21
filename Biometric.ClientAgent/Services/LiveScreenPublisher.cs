using System.Diagnostics;
using Windows.Graphics.Capture;

namespace Biometric.ClientAgent.Services;

internal sealed class LiveScreenPublisher
{
    public static async Task PublishAsync(GraphicsCaptureItem selected, string url, string token, int fps,
        CancellationToken ct)
    {
        // Path is provisioned locally by IT, not accepted from an API request.
        var executable = Environment.GetEnvironmentVariable("ZEMS_FFMPEG_PATH");
        if (string.IsNullOrWhiteSpace(executable) || !Path.IsPathFullyQualified(executable) || !File.Exists(executable))
            throw new FileNotFoundException("Configure ZEMS_FFMPEG_PATH.");
        var endpoint = new Uri(url);
        if (endpoint.Scheme != "https" && !(endpoint.Scheme == "http" && endpoint.IsLoopback))
            throw new InvalidOperationException("Media publication requires HTTPS outside localhost.");
        var size = selected.Size;
        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false, RedirectStandardInput = true, RedirectStandardError = true,
            CreateNoWindow = true
        };
        fps = Math.Clamp(fps, 1, 10);
        string[] args = ["-hide_banner", "-loglevel", "warning",
            "-f", "rawvideo", "-pixel_format", "bgra", "-video_size", $"{size.Width}x{size.Height}",
            "-framerate", fps.ToString(System.Globalization.CultureInfo.InvariantCulture), "-i", "pipe:0",
            "-vf", "scale=1920:1080:force_original_aspect_ratio=decrease:force_divisible_by=2",
            "-c:v", "libx264", "-preset", "ultrafast", "-tune", "zerolatency", "-pix_fmt", "yuv420p",
            "-bf", "0", "-g", fps.ToString(System.Globalization.CultureInfo.InvariantCulture),
            "-b:v", "2500k", "-maxrate", "3000k", "-bufsize", "1500k", "-an",
            "-strict", "experimental", "-f", "whip", "-authorization", token, url];
        foreach (var arg in args) info.ArgumentList.Add(arg);
        ct.ThrowIfCancellationRequested();
        using var process = Process.Start(info) ?? throw new InvalidOperationException("FFmpeg failed to start.");
        void Kill() { try { if (!process.HasExited) process.Kill(entireProcessTree: true); } catch (InvalidOperationException) { } }
        using var cancellation = ct.Register(Kill);
        // Drain stderr without logging bearer tokens or capture data.
        var drain = process.StandardError.ReadToEndAsync();
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var capture = LiveScreenCaptureService.CaptureAsync(selected, process.StandardInput.BaseStream, fps, size.Width, size.Height, stop.Token);
            var exited = process.WaitForExitAsync(ct);
            var completed = await Task.WhenAny(capture, exited);
            await stop.CancelAsync();
            if (completed == exited && !ct.IsCancellationRequested)
                throw new InvalidOperationException("Media encoder stopped.");
            await capture;
        }
        finally
        {
            Kill();
            await process.WaitForExitAsync(CancellationToken.None);
            await drain;
        }
    }
}
