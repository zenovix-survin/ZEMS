
using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Biometric.ClientAgent.Services;

internal static class BrowserNativeMessagingHost
{
    private const string PipeName = "ZemsBrowserActivityPipe";
    private const int MaxMessageBytes = 1024 * 1024;

    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ZEMS",
        "BrowserNativeHost",
        "native-host.log");

    private static void Log(string message)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
            File.AppendAllText(
                LogPath,
                $"{DateTime.UtcNow:O} {message}{Environment.NewLine}");
        }
        catch
        {
            // Diagnostics must never interfere with Native Messaging stdout.
        }
    }

    public static async Task<int> RunAsync()
    {
        Log($"START PID={Environment.ProcessId}");

        try
        {
            Log("Connecting to named pipe...");

            await using var pipe = new NamedPipeClientStream(
                ".",
                PipeName,
                PipeDirection.Out,
                PipeOptions.Asynchronous);

            await pipe.ConnectAsync(10000);
            Log("Named pipe connected.");

            await using var writer = new StreamWriter(
                pipe,
                new UTF8Encoding(false))
            {
                AutoFlush = true
            };

            var input = Console.OpenStandardInput();
            var lengthBuffer = new byte[4];
            var messageCount = 0;

            while (await ReadExactlyAsync(input, lengthBuffer, true))
            {
                var length = BitConverter.ToInt32(lengthBuffer, 0);

                if (length <= 0 || length > MaxMessageBytes)
                {
                    Log($"INVALID MESSAGE LENGTH: {length}");
                    return 2;
                }

                var payload = new byte[length];

                if (!await ReadExactlyAsync(input, payload, false))
                {
                    Log("INCOMPLETE MESSAGE");
                    return 3;
                }

                using var document = JsonDocument.Parse(payload);

                await writer.WriteLineAsync(
                    Encoding.UTF8.GetString(payload));

                messageCount++;

                if (messageCount == 1 || messageCount % 20 == 0)
                    Log($"Forwarded messages: {messageCount}");
            }

            Log($"STDIN CLOSED. Messages forwarded: {messageCount}");
            return 0;
        }
        catch (Exception ex)
        {
            Log($"FATAL ERROR: {ex}");
            return 1;
        }
    }

    private static async Task<bool> ReadExactlyAsync(
        Stream stream,
        byte[] buffer,
        bool allowEof)
    {
        var offset = 0;

        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(
                buffer.AsMemory(offset));

            if (read == 0)
            {
                if (allowEof && offset == 0)
                    return false;

                throw new EndOfStreamException();
            }

            offset += read;
        }

        return true;
    }
}
