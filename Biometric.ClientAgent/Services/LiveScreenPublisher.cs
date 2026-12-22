using System.Diagnostics;
using System.Globalization;

namespace Biometric.ClientAgent.Services;

internal sealed class LiveScreenPublisher
{
    private static readonly object EncoderLock = new();
    private static string? _cachedEncoder;

    public static async Task PublishAsync(
        DxgiDisplayInfo target,
        string url,
        string token,
        int fps,
        CancellationToken ct)
    {
        // Path is provisioned locally by IT, not accepted from an API request.
        var executable = Environment.GetEnvironmentVariable("ZEMS_FFMPEG_PATH");
        if (string.IsNullOrWhiteSpace(executable) || !Path.IsPathFullyQualified(executable) || !File.Exists(executable))
            throw new FileNotFoundException("Configure ZEMS_FFMPEG_PATH.");

        var endpoint = new Uri(url);
        if (endpoint.Scheme != "https" && !(endpoint.Scheme == "http" && endpoint.IsLoopback))
            throw new InvalidOperationException("Media publication requires HTTPS outside localhost.");

        fps = Math.Clamp(fps, 1, 15);
        var encoder = SelectEncoder(executable);

        var info = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            RedirectStandardInput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };

        var gop = fps.ToString(CultureInfo.InvariantCulture);
        var args = new List<string>
        {
            "-hide_banner", "-loglevel", "warning",
            "-f", "rawvideo",
            "-pixel_format", "bgra",
            "-video_size", $"{target.Width}x{target.Height}",
            "-framerate", gop,
            "-i", "pipe:0",
            "-vf", "scale=1920:1080:force_original_aspect_ratio=decrease:force_divisible_by=2"
        };

        args.AddRange(BuildEncoderArgs(encoder, gop));

        args.AddRange([
            "-pix_fmt", "yuv420p",
            "-g", gop,
            "-b:v", "2500k",
            "-maxrate", "3000k",
            "-bufsize", "1500k",
            "-an",
            "-strict", "experimental",
            "-f", "whip",
            "-authorization", token,
            url
        ]);

        foreach (var arg in args) info.ArgumentList.Add(arg);

        ct.ThrowIfCancellationRequested();
        using var process = Process.Start(info) ?? throw new InvalidOperationException("FFmpeg failed to start.");

        void Kill()
        {
            try
            {
                if (!process.HasExited) process.Kill(entireProcessTree: true);
            }
            catch (InvalidOperationException) { }
        }

        using var cancellation = ct.Register(Kill);
        // Drain stderr without logging bearer tokens or capture data.
        var drain = process.StandardError.ReadToEndAsync();
        try
        {
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(ct);
            var capture = LiveScreenCaptureService.CaptureAsync(target, process.StandardInput.BaseStream, fps, stop.Token);
            var exited = process.WaitForExitAsync(ct);
            var completed = await Task.WhenAny(capture, exited);
            await stop.CancelAsync();

            if (completed == exited && !ct.IsCancellationRequested)
                throw new InvalidOperationException($"Media encoder ({encoder}) stopped unexpectedly.");

            await capture;
        }
        finally
        {
            Kill();
            await process.WaitForExitAsync(CancellationToken.None);
            await drain;
        }
    }

    private static string[] BuildEncoderArgs(string encoder, string gop) => encoder switch
    {
        "h264_nvenc" => ["-c:v", "h264_nvenc", "-preset", "p1", "-tune", "ll", "-zerolatency", "1", "-bf", "0"],
        "h264_qsv" => ["-c:v", "h264_qsv", "-preset", "veryfast", "-bf", "0"],
        "h264_amf" => ["-c:v", "h264_amf", "-usage", "ultralowlatency", "-bf", "0"],
        _ => ["-c:v", "libx264", "-preset", "ultrafast", "-tune", "zerolatency", "-bf", "0", "-keyint_min", gop]
    };

    private static string SelectEncoder(string ffmpegPath)
    {
        lock (EncoderLock)
        {
            if (_cachedEncoder != null) return _cachedEncoder;

            // Only pick hardware encoders that can actually initialize a test frame on this host.
            foreach (var candidate in new[] { "h264_nvenc", "h264_qsv", "h264_amf" })
            {
                if (ProbeEncoder(ffmpegPath, candidate))
                {
                    _cachedEncoder = candidate;
                    return _cachedEncoder;
                }
            }

            _cachedEncoder = "libx264";
            return _cachedEncoder;
        }
    }

    private static bool ProbeEncoder(string ffmpegPath, string encoder)
    {
        try
        {
            var psi = new ProcessStartInfo(ffmpegPath)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            string[] args =
            [
                "-hide_banner", "-loglevel", "error",
                "-f", "lavfi", "-i", "color=c=black:s=256x144:d=0.1",
                "-frames:v", "1",
                "-c:v", encoder,
                "-f", "null", "-"
            ];
            foreach (var a in args) psi.ArgumentList.Add(a);

            using var proc = Process.Start(psi);
            if (proc == null) return false;
            if (!proc.WaitForExit(3000))
            {
                try { proc.Kill(entireProcessTree: true); } catch { }
                return false;
            }
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
