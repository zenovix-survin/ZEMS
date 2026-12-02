using System.IO.Pipes;
using System.Net;
using System.Security.Principal;
using System.Text.Json;

namespace Biometric.ClientAgent.Services;

public sealed class AgentPipeHttpHandler : HttpMessageHandler
{
    private const string PipeName = "ZemsAgentPipe";
    private const int MaxMessageSize = 12 * 1024 * 1024;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    protected override async Task<HttpResponseMessage> SendAsync(
        HttpRequestMessage request,
        CancellationToken cancellationToken)
    {
        if (request.Method != HttpMethod.Post)
            throw new NotSupportedException("Only POST is supported.");

        var uri = request.RequestUri
            ?? throw new InvalidOperationException("Request URI is missing.");

        var body = request.Content == null
            ? []
            : await request.Content.ReadAsByteArrayAsync(cancellationToken);

        var pipeRequest = new PipeRequest
        {
            Method = request.Method.Method,
            PathAndQuery = uri.PathAndQuery,
            ContentType = request.Content?.Headers.ContentType?.ToString(),
            Body = body
        };

        var payload = JsonSerializer.SerializeToUtf8Bytes(
            pipeRequest,
            JsonOptions);

        if (payload.Length > MaxMessageSize)
            throw new InvalidOperationException(
                "Pipe request exceeds maximum allowed size.");

        using var pipe = new NamedPipeClientStream(
            ".",
            PipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous,
            TokenImpersonationLevel.Impersonation);

        await pipe.ConnectAsync(5000, cancellationToken);

        var length = BitConverter.GetBytes(payload.Length);

        await pipe.WriteAsync(length, cancellationToken);
        await pipe.WriteAsync(payload, cancellationToken);
        await pipe.FlushAsync(cancellationToken);

        var responseLengthBuffer = new byte[4];

        await pipe.ReadExactlyAsync(
            responseLengthBuffer,
            cancellationToken);

        int responseLength =
            BitConverter.ToInt32(responseLengthBuffer);

        if (responseLength <= 0 ||
            responseLength > MaxMessageSize)
        {
            throw new InvalidDataException(
                "Invalid AgentService response size.");
        }

        var responseBuffer = new byte[responseLength];

        await pipe.ReadExactlyAsync(
            responseBuffer,
            cancellationToken);

        var result = JsonSerializer.Deserialize<PipeResponse>(
            responseBuffer,
            JsonOptions)
            ?? throw new InvalidDataException(
                "Invalid AgentService response.");

        var response = new HttpResponseMessage(
            (HttpStatusCode)result.StatusCode)
        {
            Content = new ByteArrayContent(result.Body ?? [])
        };

        if (!string.IsNullOrWhiteSpace(result.ContentType))
        {
            response.Content.Headers.TryAddWithoutValidation(
                "Content-Type",
                result.ContentType);
        }

        return response;
    }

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