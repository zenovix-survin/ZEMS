using Biometric.AgentService.Configuration;
using Microsoft.AspNetCore.SignalR.Client;
namespace Biometric.AgentService.Services;

public sealed class LiveScreenConnectionService : BackgroundService
{
    private readonly AgentServiceConfig _config;
    private readonly CredentialStore _credentials;

    private readonly ILogger<LiveScreenConnectionService> _logger;
    private readonly LiveScreenSignalQueue _signals;

    private HubConnection? _connection;

    public LiveScreenConnectionService(
        AgentServiceConfig config,
        CredentialStore credentials,
        LiveScreenSignalQueue signals,
        ILogger<LiveScreenConnectionService> logger)
    {
        _config = config;
        _credentials = credentials;
        _signals = signals;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("LiveScreenConnectionService started.");

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                var token = _credentials.ReadDeviceAccessToken();

                if (string.IsNullOrWhiteSpace(token))
                {
                    await Task.Delay(
                        TimeSpan.FromSeconds(10),
                        stoppingToken);

                    continue;
                }

                var apiBaseUrl = _credentials.ReadApiBaseUrl();

                if (string.IsNullOrWhiteSpace(apiBaseUrl))
                {
                    apiBaseUrl = _config.ApiBaseUrl;
                }

                if (!Uri.TryCreate(
                        apiBaseUrl,
                        UriKind.Absolute,
                        out var baseUri) ||
                    baseUri.Scheme != Uri.UriSchemeHttps)
                {
                    _logger.LogWarning("LiveScreen: Valid HTTPS API URL required.");

                    await Task.Delay(TimeSpan.FromSeconds(15),
                        stoppingToken);

                    continue;
                }

                var hubUrl =
                    apiBaseUrl.TrimEnd('/') + "/hubs/device-connection";

                await ConnectAsync(hubUrl,stoppingToken);

                await MonitorConnectionAsync(stoppingToken);
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception ex)
            {
                _logger.LogWarning(
                    "LiveScreen connection failed. ErrorType={ErrorType}",
                    ex.GetType().Name);
            }
            finally
            {
                await DisposeConnectionAsync();
            }

            try
            {
                await Task.Delay(
                    TimeSpan.FromSeconds(5),
                    stoppingToken);
            }
            catch (OperationCanceledException)
            {
                break;
            }
        }
    }

    private async Task ConnectAsync(string hubUrl,CancellationToken ct)
    {
        _connection = new HubConnectionBuilder()
            .WithUrl(hubUrl, options =>
            {
                options.AccessTokenProvider = () =>
                    Task.FromResult(
                        _credentials.ReadDeviceAccessToken());
            })
            .WithAutomaticReconnect(
                new[]
                {
                    TimeSpan.Zero,
                    TimeSpan.FromSeconds(2),
                    TimeSpan.FromSeconds(5),
                    TimeSpan.FromSeconds(10)
                })
            .Build();

        _connection.On<Guid, int, DateTime>(
    "LiveViewRequested",
    (sessionId, employeeId, expiresAtUtc) =>
    {
        if (expiresAtUtc.ToUniversalTime() <= DateTime.UtcNow)
        {
            _logger.LogWarning(
                "Expired live viewing request ignored. Session={SessionId}",
                sessionId);

            return;
        }

        _signals.RecordStart(sessionId, expiresAtUtc);
        _logger.LogInformation(
            "Live viewing request received and queued for ClientAgent. " +
            "Session={SessionId}, Employee={EmployeeId}, Expires={Expires}",
            sessionId,
            employeeId,
            expiresAtUtc);
    });

        _connection.On<Guid>(
            "LiveViewStopped",
            sessionId =>
            {
                _signals.RecordStop(sessionId);
                _logger.LogInformation(
                    "Live viewing stop received and queued for ClientAgent. Session={SessionId}",
                    sessionId);
            });

        _connection.Reconnecting += error =>
        {
            _logger.LogWarning(
                "LiveScreen device connection reconnecting.");

            return Task.CompletedTask;
        };

        _connection.Reconnected += connectionId =>
        {
            _logger.LogInformation(
                "LiveScreen device connection restored.");

            return Task.CompletedTask;
        };

        _connection.Closed += error =>
        {
            _logger.LogInformation(
                "LiveScreen device connection closed.");

            return Task.CompletedTask;
        };

        await _connection.StartAsync(ct);

        _logger.LogInformation(
            "LiveScreen device connection established.");
    }

    private async Task MonitorConnectionAsync(CancellationToken ct)
    {
        while (!ct.IsCancellationRequested &&
               _connection != null &&
               _connection.State !=
                   HubConnectionState.Disconnected)
        {
            if (_connection.State ==
                HubConnectionState.Connected)
            {
                using var pingCts =
                    CancellationTokenSource
                        .CreateLinkedTokenSource(ct);

                pingCts.CancelAfter(
                    TimeSpan.FromSeconds(10));

                await _connection.InvokeCoreAsync<object>(
                    "Ping",
                    Array.Empty<object>(),
                    pingCts.Token);
            }

            await Task.Delay(
                TimeSpan.FromSeconds(20),
                ct);
        }
    }

    private async Task DisposeConnectionAsync()
    {
        var connection = _connection;

        _connection = null;

        if (connection == null)
            return;

        try
        {
            await connection.DisposeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                "LiveScreen connection cleanup failed. ErrorType={ErrorType}",
                ex.GetType().Name);
        }
    }
}
//This service maintains an outbound SignalR connection, automatically reconnects after failures and obtains device credentials from your existing secure storage.