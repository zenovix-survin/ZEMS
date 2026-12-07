using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json;
using Biometric.ClientAgent.Models;
using Microsoft.Extensions.Logging;

namespace Biometric.ClientAgent.Services;

public sealed class BrowserActivityPipeServer
{
    private const string PipeName = "ZemsBrowserActivityPipe";
    private const int MaxConnections = 10;
    private readonly ILogger<BrowserActivityPipeServer> _logger;

    public BrowserActivityPipeServer(ILogger<BrowserActivityPipeServer> logger) => _logger = logger;

    public async Task RunAsync(CancellationToken ct)
    {
        _logger.LogInformation("Browser activity pipe listening.");
        var handlers = new ConcurrentBag<Task>();

        try
        {
            while (!ct.IsCancellationRequested)
            {
                var pipe = new NamedPipeServerStream(PipeName, PipeDirection.In, MaxConnections,
                    PipeTransmissionMode.Byte, PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);
                try
                {
                    await pipe.WaitForConnectionAsync(ct);
                    handlers.Add(HandleClientAsync(pipe, ct));
                }
                catch
                {
                    await pipe.DisposeAsync();
                    throw;
                }
            }
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        finally
        {
            try { await Task.WhenAll(handlers); }
            catch (OperationCanceledException) { }
        }
    }

    private async Task HandleClientAsync(NamedPipeServerStream pipe, CancellationToken ct)
    {
        await using (pipe)
        using (var reader = new StreamReader(pipe))
        {
            try
            {
                while (pipe.IsConnected && !ct.IsCancellationRequested)
                {
                    var line = await reader.ReadLineAsync(ct);
                    if (line is null) break;
                    ProcessMessage(line);
                }
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
            catch (Exception ex) { _logger.LogDebug(ex, "Browser native host disconnected."); }
        }
    }

    private void ProcessMessage(string json)
    {
        try
        {
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;
            var type = root.GetProperty("type").GetString();
            var browser = root.TryGetProperty("browser", out var b) ? b.GetString() : null;
            var timestamp = root.TryGetProperty("observedAtUtc", out var t) &&
                DateTime.TryParse(t.GetString(), out var parsed) ? parsed.ToUniversalTime() : DateTime.UtcNow;

            if (type == "active-tab")
            {
                var url = root.TryGetProperty("url", out var u) ? u.GetString() : null;
                var title = root.TryGetProperty("title", out var ti) ? ti.GetString() : null;
                if (Uri.TryCreate(url, UriKind.Absolute, out var uri) &&
                    (uri.Scheme == Uri.UriSchemeHttp || uri.Scheme == Uri.UriSchemeHttps))
                    BrowserActivityState.Update(browser, uri.AbsoluteUri, title, true, timestamp);
                else
                    // An active restricted/internal page must clear the previous website URL.
                    BrowserActivityState.Update(browser, null, null, true, timestamp);
            }
            else if (type == "browser-focus")
            {
                var focused = root.TryGetProperty("focused", out var focus) && focus.GetBoolean();
                BrowserActivityState.Update(browser, null, null, focused, timestamp);
            }
        }
        catch (Exception ex) { _logger.LogDebug(ex, "Ignoring invalid browser activity message."); }
    }
}
