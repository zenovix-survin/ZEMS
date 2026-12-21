using System.Text.Json;
using BiometricSystem.Biometric.Api.Configuration;
using BiometricSystem.Biometric.Application.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using static BiometricSystem.Biometric.Application.DTOs.LiveScreenDto;

namespace BiometricSystem.Biometric.Api.Services;

// MediaMTX's control API must be private (loopback). A successful
// session creation or WHIP HTTP response does not establish active video.
public sealed class LiveScreenMediaSupervisor(
    IServiceScopeFactory scopes, LiveScreenSessionRegistry sessions,
    LiveScreenReadiness readiness, MediaAuthorizationService media,
    IOptions<LiveScreenOptions> options, ILogger<LiveScreenMediaSupervisor> logger) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (!options.Value.Enabled) return;
        var baseUri = new Uri(options.Value.MediaControlBaseUrl.TrimEnd('/') + "/");
        if (!baseUri.IsLoopback) throw new InvalidOperationException("Media control API must be loopback.");
        using var http = new HttpClient { BaseAddress = baseUri, Timeout = TimeSpan.FromSeconds(3) };
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(stoppingToken))
        {
            try
            {
                using var scope = scopes.CreateScope();
                var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
                var snapshot = sessions.Snapshot();
                foreach (var s in snapshot)
                {
                    var m = await db.EmployeeComputerMappings.AsNoTracking().Where(x =>
                        x.IsActive && x.EmployeeId == s.EmployeeId && x.ComputerDeviceId == s.DeviceId &&
                        x.Employee != null && x.Employee.IsActive && x.ComputerDevice != null &&
                        x.ComputerDevice.IsActive).Take(2).ToListAsync(stoppingToken);
                    if (m.Count != 1 || !readiness.Authorized(m[0]) ||
                        !readiness.IsReady(s.DeviceId, s.EmployeeId, m[0].Id))
                    {
                        sessions.StopDeviceSession(s.SessionId, s.DeviceId, s.EmployeeId);
                        media.RevokeSession(s.SessionId);
                    }
                }

                // Handle the versioned route and the renamed route in newer releases.
                var prefix = "v3/webrtcsessions";
                using var probe = await http.GetAsync(prefix + "/list?itemsPerPage=100&page=0", stoppingToken);
                if (probe.StatusCode == System.Net.HttpStatusCode.NotFound) prefix = "v3/webrtc/sessions";
                var published = new HashSet<Guid>();
                for (int page = 0; ; page++)
                {
                    using var response = await http.GetAsync($"{prefix}/list?itemsPerPage=100&page={page}", stoppingToken);
                    response.EnsureSuccessStatusCode();
                    using var json = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(stoppingToken));
                    var items = json.RootElement.GetProperty("items");
                    if (items.ValueKind == JsonValueKind.Null) break;
                    foreach (var item in items.EnumerateArray())
                    {
                        var path = item.GetProperty("path").GetString() ?? "";
                        if (!path.StartsWith("live/", StringComparison.Ordinal)) continue;
                        var id = item.GetProperty("id").GetString() ?? "";
                        var action = item.GetProperty("state").GetString() ?? "";
                        var bound = media.GetBoundSession(path, action, id);
                        if (bound == null)
                        {
                            using var kicked = await http.PostAsync($"{prefix}/kick/{Uri.EscapeDataString(id)}", null, stoppingToken);
                            if (kicked.StatusCode != System.Net.HttpStatusCode.NotFound) kicked.EnsureSuccessStatusCode();
                            continue;
                        }
                        if (action == "publish" && item.TryGetProperty("peerConnectionEstablished", out var established) &&
                            established.GetBoolean() && item.TryGetProperty("inboundRTPPackets", out var packets) &&
                            packets.GetUInt64() > 0)
                        {
                            published.Add(bound.Value);
                            sessions.MarkMediaActive(bound.Value);
                        }
                    }
                    if (page + 1 >= json.RootElement.GetProperty("pageCount").GetInt32()) break;
                }
                foreach (var s in sessions.Snapshot())
                {
                    if ((s.Status == LiveScreenSessionStatus.Active && !published.Contains(s.SessionId)) ||
                        (s.Status == LiveScreenSessionStatus.Connecting && DateTime.UtcNow - s.CreatedAtUtc > TimeSpan.FromSeconds(45)))
                    {
                        sessions.StopDeviceSession(s.SessionId, s.DeviceId, s.EmployeeId);
                        media.RevokeSession(s.SessionId);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
            catch (Exception ex)
            {
                // Fail closed; local clients stop on the next successful poll or timeout.
                foreach (var s in sessions.Snapshot())
                {
                    sessions.StopDeviceSession(s.SessionId, s.DeviceId, s.EmployeeId);
                    media.RevokeSession(s.SessionId);
                }
                logger.LogWarning("Live media supervisor failed: {ErrorType}", ex.GetType().Name);
            }
        }
    }
}
