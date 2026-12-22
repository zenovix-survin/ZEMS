using System.Diagnostics;
using System.IO.Pipes;
using System.Net;
using System.Net.Http.Headers;
using System.Runtime.InteropServices;
using System.Security.AccessControl;
using System.Security.Principal;
using System.Text.Json;
using Microsoft.Win32.SafeHandles;
using Biometric.AgentService.Configuration;

namespace Biometric.AgentService.Services;

public sealed class AgentPipeServer : BackgroundService
{
    public const string PipeName = "ZemsAgentPipe";

    private const int MaxMessageSize = 12 * 1024 * 1024;
    private const int MaxConcurrentConnections = 4; //Four concurrent connections are available

    private static readonly TimeSpan ConnectionTimeout =TimeSpan.FromSeconds(45); //The 45-second time prevents an incomplete request from occupying connection indefinitely.
    private readonly AgentServiceConfig _config;
    private readonly CredentialStore _credentials;
    private readonly HttpClient _http;
    private readonly LiveScreenSignalQueue _signals;
    private readonly ILogger<AgentPipeServer> _logger;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    public AgentPipeServer(
        AgentServiceConfig config,
        CredentialStore credentials,
        HttpClient http,
        LiveScreenSignalQueue signals,
        ILogger<AgentPipeServer> logger)
    {
        _config = config;
        _credentials = credentials;
        _http = http;
        _signals = signals;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation(
            "Agent Named Pipe server starting. MaxConnections={MaxConnections}",
            MaxConcurrentConnections);

        var workers = Enumerable
            .Range(0, MaxConcurrentConnections)
            .Select(workerId =>
                RunPipeWorkerAsync(workerId, stoppingToken))
            .ToArray();

        await Task.WhenAll(workers);

        _logger.LogInformation(
            "Agent Named Pipe server stopped.");
    }

    private async Task RunPipeWorkerAsync(
    int workerId,
    CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                using var pipe = CreatePipe();

                await pipe.WaitForConnectionAsync(stoppingToken);

                using var connectionCts =
                    CancellationTokenSource
                        .CreateLinkedTokenSource(stoppingToken);

                connectionCts.CancelAfter(ConnectionTimeout);

                await HandleConnectionAsync(
                    pipe,
                    connectionCts.Token);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning(
                    "AgentPipe worker {WorkerId}: request timed out.",
                    workerId);
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    ex,
                    "AgentPipe worker {WorkerId}: request failed.",
                    workerId);

                try
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds(2),
                        stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private static NamedPipeServerStream CreatePipe()
    {
        var security = new PipeSecurity();

        security.SetAccessRuleProtection(
            isProtected: true,
            preserveInheritance: false);

        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.LocalSystemSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));

        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.BuiltinAdministratorsSid, null),
            PipeAccessRights.FullControl,
            AccessControlType.Allow));

        security.AddAccessRule(new PipeAccessRule(
            new SecurityIdentifier(WellKnownSidType.AuthenticatedUserSid, null),
            PipeAccessRights.ReadWrite,
            AccessControlType.Allow));

        return NamedPipeServerStreamAcl.Create(
     PipeName,
     PipeDirection.InOut,
     MaxConcurrentConnections,
     PipeTransmissionMode.Byte,
     PipeOptions.Asynchronous,
     8192,
     8192,
     security);
    }

    private async Task HandleConnectionAsync(
        NamedPipeServerStream pipe,
        CancellationToken ct)
    {
        var (windowsUser, sessionId) = ValidateClient(pipe);

        var lengthBuffer = new byte[4];

        await pipe.ReadExactlyAsync(lengthBuffer, ct);

        int length = BitConverter.ToInt32(lengthBuffer);

        if (length <= 0 || length > MaxMessageSize)
            throw new InvalidDataException("Invalid pipe request size.");

        var buffer = new byte[length];

        await pipe.ReadExactlyAsync(buffer, ct);

        var request = JsonSerializer.Deserialize<PipeRequest>(
            buffer,
            JsonOptions)
            ?? throw new InvalidDataException("Invalid pipe request.");

        if (!string.Equals(request.Method, "POST",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                "Only POST requests are permitted.");
        }

        if (string.Equals(request.PathAndQuery.Split('?')[0], "/local/live-screen/signal", StringComparison.OrdinalIgnoreCase))
        {
            var snapshot = _signals.Read();
            var localResponse = new PipeResponse
            {
                StatusCode = 200,
                ContentType = "application/json",
                Body = JsonSerializer.SerializeToUtf8Bytes(snapshot, JsonOptions)
            };
            await WriteResponseAsync(pipe, localResponse, ct);
            return;
        }

        if (!IsAllowedPath(request.PathAndQuery))
            throw new UnauthorizedAccessException(
                "Requested API endpoint is not allowed.");

        var token = WindowsIdentity.RunImpersonated(
     SafeAccessTokenHandle.InvalidHandle,
     () => _credentials.ReadDeviceAccessToken());

        if (string.IsNullOrWhiteSpace(token))
        {
            throw new UnauthorizedAccessException(
                "Device access token is unavailable to AgentService.");
        }

        using var outgoing = new HttpRequestMessage(
            HttpMethod.Post,
            request.PathAndQuery);

        outgoing.Headers.Authorization =
            new AuthenticationHeaderValue("Bearer", token);

        outgoing.Headers.TryAddWithoutValidation(
            "X-Agent-Windows-User",
            windowsUser);

        outgoing.Headers.TryAddWithoutValidation(
            "X-Agent-Session-Id",
            sessionId.ToString());

        var content = new ByteArrayContent(request.Body ?? []);

        if (!string.IsNullOrWhiteSpace(request.ContentType))
        {
            content.Headers.TryAddWithoutValidation(
                "Content-Type",
                request.ContentType);
        }

        outgoing.Content = content;

        using var response = await _http.SendAsync(
            outgoing,
            HttpCompletionOption.ResponseContentRead,
            ct);

        var responseBody =
            await response.Content.ReadAsByteArrayAsync(ct);
        _logger.LogInformation(
        "AgentPipe: Endpoint={Endpoint}, WindowsUser={WindowsUser}, HTTP={StatusCode}",
         request.PathAndQuery,
         windowsUser,
         (int)response.StatusCode);

        var pipeResponse = new PipeResponse
        {
            StatusCode = (int)response.StatusCode,
            ContentType = response.Content.Headers.ContentType?.ToString(),
            Body = responseBody
        };

        await WriteResponseAsync(pipe, pipeResponse, ct);
    }

    private (string UserName, uint SessionId) ValidateClient(
        NamedPipeServerStream pipe)
    {
        string? userName = null;

        // Obtain the connecting client's Windows identity.
        pipe.RunAsClient(() =>
        {
            using var identity = WindowsIdentity.GetCurrent();
            userName = identity.Name;
        });

        if (string.IsNullOrWhiteSpace(userName))
            throw new UnauthorizedAccessException(
                "Could not identify pipe client.");

        if (!GetNamedPipeClientProcessId(
                pipe.SafePipeHandle,
                out uint processId))
        {
            throw new UnauthorizedAccessException(
                "Could not identify connecting process.");
        }

        if (!ProcessIdToSessionId(processId, out uint sessionId))
            throw new UnauthorizedAccessException(
                "Could not identify client session.");

        using var process = Process.GetProcessById((int)processId);

        if (!string.Equals(
                process.ProcessName,
                "BiometricClientAgent",
                StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Only BiometricClientAgent can connect.");
        }

        if (process.SessionId != sessionId)
            throw new UnauthorizedAccessException(
                "Client session validation failed.");

        // Verify that the connecting executable is the configured agent.
        var actualPath = process.MainModule?.FileName;

        if (string.IsNullOrWhiteSpace(actualPath) ||
            !string.Equals(
                Path.GetFullPath(actualPath),
                Path.GetFullPath(_config.ClientAgentExePath),
                StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "Unexpected ClientAgent executable.");
        }

        return (userName, sessionId);
    }

 private static bool IsAllowedPath(string path)
{
    return path.Split('?')[0]
        .ToLowerInvariant() switch
    {
        "/api/monitoring/activities" => true,

        "/api/monitoring/screenshot" => true,

        "/api/monitoring/client-status" => true,

        "/api/live-screen/device/publish" => true,
        "/api/live-screen/device/pending" => true,

        "/api/live-screen/device/stop" => true,

        _ => false
    };
}

    private static async Task WriteResponseAsync(
        Stream stream,
        PipeResponse response,
        CancellationToken ct)
    {
        var bytes = JsonSerializer.SerializeToUtf8Bytes(
            response,
            JsonOptions);

        var length = BitConverter.GetBytes(bytes.Length);

        await stream.WriteAsync(length, ct);
        await stream.WriteAsync(bytes, ct);
        await stream.FlushAsync(ct);
    }

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetNamedPipeClientProcessId(
        SafePipeHandle pipe,
        out uint clientProcessId);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool ProcessIdToSessionId(
        uint processId,
        out uint sessionId);

    private sealed class PipeRequest
    {
        public string Method { get; set; } = "";
        public string PathAndQuery { get; set; } = "";
        public string? ContentType { get; set; }
        public byte[] Body { get; set; } = [];
    }

    private sealed class PipeResponse
    {
        public int StatusCode { get; set; }
        public string? ContentType { get; set; }
        public byte[] Body { get; set; } = [];
    }
}
//This pipe server allows only the three current ClientAgent POST endpoints. It derives the Windows username and session from the connecting process
//rather than trusting those values in the request body.