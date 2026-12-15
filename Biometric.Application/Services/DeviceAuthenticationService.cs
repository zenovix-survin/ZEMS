using System.Security.Cryptography;
using System.Text;
using BiometricSystem.Biometric.Application.Data;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Api.Services;

public sealed class DeviceAuthenticationService
{
    private readonly AppDbContext _context;

    public DeviceAuthenticationService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<int?> AuthenticateAsync(string deviceToken,CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(deviceToken) ||
            deviceToken.Length > 512)
        {
            return null;
        }

        var tokenHash = Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(deviceToken)));

        var now = DateTime.UtcNow;

        var deviceId = await _context.ComputerDevices
            .AsNoTracking()
            .Where(x =>
                x.IsActive &&
                x.DeviceAccessTokenHash == tokenHash &&
                x.DeviceAccessTokenExpiresAtUtc > now)
            .Select(x => (int?)x.Id)
            .FirstOrDefaultAsync(ct);

        return deviceId;
    }
}