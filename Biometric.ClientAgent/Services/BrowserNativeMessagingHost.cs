using System.IO.Pipes;
using System.Text;
using System.Text.Json;

namespace Biometric.ClientAgent.Services;

/// <summary>
/// Native Messaging entry point used when Chrome or Edge launches this same
/// ClientAgent executable as a stdio host. Normal tray-agent startup is unchanged.
/// </summary>
internal static class BrowserNativeMessagingHost
{
    private const string PipeName = "ZemsBrowserActivityPipe";
    private const int MaxMessageBytes = 1024 * 1024;

    public static async Task<int> RunAsync()
    {
        try
        {
            await using var pipe = new NamedPipeClientStream(".", PipeName, PipeDirection.Out, PipeOptions.Asynchronous);
            await pipe.ConnectAsync(5000);
            await using var writer = new StreamWriter(pipe, new UTF8Encoding(false)) { AutoFlush = true };
            var input = Console.OpenStandardInput();
            var lengthBuffer = new byte[4];

            while (await ReadExactlyAsync(input, lengthBuffer, true))
            {
                var length = BitConverter.ToInt32(lengthBuffer, 0);
                if (length <= 0 || length > MaxMessageBytes) return 2;
                var payload = new byte[length];
                if (!await ReadExactlyAsync(input, payload, false)) return 3;
                using var _ = JsonDocument.Parse(payload);
                await writer.WriteLineAsync(Encoding.UTF8.GetString(payload));
            }
            return 0;
        }
        catch { return 1; }
    }

    private static async Task<bool> ReadExactlyAsync(Stream stream, byte[] buffer, bool allowEof)
    {
        var offset = 0;
        while (offset < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(offset));
            if (read == 0)
            {
                if (allowEof && offset == 0) return false;
                throw new EndOfStreamException();
            }
            offset += read;
        }
        return true;
    }
}