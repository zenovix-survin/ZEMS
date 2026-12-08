using Azure.Core;
using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using System.Security.Cryptography;
using static BiometricSystem.Biometric.Application.DTOs.MonitoringDto;
namespace BiometricSystem.Biometric.Application.Services
{
    public class MonitoringService : IMonitoringService
    {
        private readonly AppDbContext _context;
        private readonly ILogger<MonitoringService> _logger;


        public MonitoringService(AppDbContext context, ILogger<MonitoringService> logger)
        {
            _context = context;
            _logger = logger;
        }

        // ------------------------------------------------
        // DEVICE REGISTRATION
        // ------------------------------------------------

        public async Task<RegisterComputerResponseDto?> RegisterComputerAsync(
      RegisterComputerRequestDto request)
        {
            if (string.IsNullOrWhiteSpace(request.EnrollmentToken) ||
                string.IsNullOrWhiteSpace(request.MachineName) ||
                string.IsNullOrWhiteSpace(request.MacAddress) ||
                string.IsNullOrWhiteSpace(request.OperatingSystem))
            {
                return null;
            }

            var now = DateTime.UtcNow;

            var machineName = request.MachineName.Trim();
            var macAddress = request.MacAddress.Trim();
            var enrollmentToken = request.EnrollmentToken.Trim();

            // Find an unused, unexpired enrollment belonging to an active employee.
            var pendingEnrollments = await _context.PendingComputerEnrollments
                .Include(p => p.Employee)
                .Where(p =>
                    !p.IsUsed &&
                    p.ExpiresAtUtc > now &&
                    p.Employee != null &&
                    p.Employee.IsActive)
                .ToListAsync();

            var pendingEnrollment = pendingEnrollments.FirstOrDefault(p =>
                BCrypt.Net.BCrypt.Verify(
                    enrollmentToken,
                    p.EnrollmentTokenHash));

            if (pendingEnrollment == null)
                return null;

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            try
            {
                // Prevent the same computer from being registered again.
                var deviceAlreadyExists = await _context.ComputerDevices
                    .AnyAsync(d =>
                        d.IsActive &&
                        (d.MachineName == machineName ||
                         d.MacAddress == macAddress));

                if (deviceAlreadyExists)
                    return null;

                // Atomically claim the enrollment so it cannot be reused.
                var claimed = await _context.PendingComputerEnrollments
                    .Where(p =>
                        p.Id == pendingEnrollment.Id &&
                        !p.IsUsed &&
                        p.ExpiresAtUtc > now)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(p => p.IsUsed, true)
                        .SetProperty(p => p.UsedAtUtc, now));

                if (claimed == 0)
                    return null;

                var accessToken = Convert.ToBase64String(
                    RandomNumberGenerator.GetBytes(48));

                var tokenExpiresAtUtc = now.AddDays(30);

                var device = new ComputerDevice
                {
                    MachineName = machineName,
                    MacAddress = macAddress,
                    OperatingSystem = request.OperatingSystem.Trim(),
                    ClientAgentVersion = request.AgentVersion?.Trim(),

                    IsActive = true,
                    RegisteredAtUtc = now,
                    LastHeartbeatUtc = now,

                    // Store SHA256 because GetAuthenticatedDeviceAsync
                    // already uses SHA256 to validate incoming device tokens.
                    DeviceAccessTokenHash = HashTokenSha256(accessToken),
                    DeviceAccessTokenExpiresAtUtc = tokenExpiresAtUtc
                };

                var mapping = new EmployeeComputerMapping
                {
                    EmployeeId = pendingEnrollment.EmployeeId,
                    ComputerDevice = device,
                    WindowsUserName = pendingEnrollment.WindowsUserName,
                    IsActive = true,
                    AssignedAtUtc = now
                };

                _context.ComputerDevices.Add(device);
                _context.EmployeeComputerMappings.Add(mapping);

                await _context.SaveChangesAsync();
                await transaction.CommitAsync();

                return new RegisterComputerResponseDto
                {
                    ComputerDeviceId = device.Id,
                    EmployeeId = pendingEnrollment.EmployeeId,
                    EmployeeCode = pendingEnrollment.Employee!.EmployeeCode,
                    WindowsUserName = pendingEnrollment.WindowsUserName,
                    DeviceAccessToken = accessToken,
                    TokenExpiresAtUtc = tokenExpiresAtUtc
                };
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task<DeviceTokenRefreshResponseDto?> RefreshDeviceTokenAsync(
          string deviceToken)
        {
            if (string.IsNullOrWhiteSpace(deviceToken))
                return null;

            var now = DateTime.UtcNow;
            var minimumExpiry = now.AddDays(-7);
            var oldTokenHash = HashTokenSha256(deviceToken);

            // Find the active device whose current token matches.
            // The 7-day grace period permits recovery after expiry.
            var device = await _context.ComputerDevices
                .AsNoTracking()
                .FirstOrDefaultAsync(d =>
                    d.IsActive &&
                    d.DeviceAccessTokenHash == oldTokenHash &&
                    d.DeviceAccessTokenExpiresAtUtc != null &&
                    d.DeviceAccessTokenExpiresAtUtc >= minimumExpiry);

            if (device == null)
                return null;

            // Device must still have an active employee assignment.
            var hasActiveMapping = await _context.EmployeeComputerMappings
                .AnyAsync(m =>
                    m.ComputerDeviceId == device.Id &&
                    m.IsActive &&
                    m.Employee != null &&
                    m.Employee.IsActive);

            if (!hasActiveMapping)
                return null;

            var newToken = Convert.ToBase64String(
                RandomNumberGenerator.GetBytes(48));

            var newTokenHash = HashTokenSha256(newToken);
            var newExpiry = now.AddDays(30);

            // Atomic rotation: only the request holding the current token
            // can successfully replace it.
            var updated = await _context.ComputerDevices
                .Where(d =>
                    d.Id == device.Id &&
                    d.IsActive &&
                    d.DeviceAccessTokenHash == oldTokenHash &&
                    d.DeviceAccessTokenExpiresAtUtc != null &&
                    d.DeviceAccessTokenExpiresAtUtc >= minimumExpiry)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(d => d.DeviceAccessTokenHash, newTokenHash)
                    .SetProperty(d => d.DeviceAccessTokenExpiresAtUtc, newExpiry));

            if (updated != 1)
                return null;

            return new DeviceTokenRefreshResponseDto
            {
                DeviceAccessToken = newToken,
                TokenExpiresAtUtc = newExpiry
            };
        }

        public async Task<bool> ReassignDeviceAsync(int deviceId, ReassignDeviceRequestDto request)
        {
            if (deviceId <= 0 ||
                request.EmployeeId <= 0 ||
                string.IsNullOrWhiteSpace(request.WindowsUserName))
                throw new ArgumentException("Valid device, employee and Windows username are required.");

            var employee = await _context.Employees
                .FirstOrDefaultAsync(e =>
                    e.Id == request.EmployeeId && e.IsActive);

            if (employee == null)
                return false;

            await using var transaction =
                await _context.Database.BeginTransactionAsync();

            var device = await _context.ComputerDevices
                .FirstOrDefaultAsync(d => d.Id == deviceId && d.IsActive);

            if (device == null)
                return false;

            var activeMappings = await _context.EmployeeComputerMappings
                .Where(m => m.ComputerDeviceId == deviceId && m.IsActive)
                .ToListAsync();

            var now = DateTime.UtcNow;

            foreach (var mapping in activeMappings)
            {
                mapping.IsActive = false;
                mapping.UnassignedAtUtc = now;
            }

            // Save deactivation first to satisfy the unique active-mapping index.
            await _context.SaveChangesAsync();

            var newMapping = new EmployeeComputerMapping
            {
                ComputerDeviceId = deviceId,
                EmployeeId = employee.Id,
                WindowsUserName = request.WindowsUserName.Trim(),
                IsActive = true,
                AssignedAtUtc = now
            };

            _context.EmployeeComputerMappings.Add(newMapping);

            await _context.SaveChangesAsync();
            await transaction.CommitAsync();

            return true;
        }

        public async Task<ProductivityRuleDto?> UpdateProductivityRuleAsync(
                                                                   int id,ProductivityRuleDto request)
        {
            var rule = await _context.ProductivityRules
                .FirstOrDefaultAsync(r => r.Id == id && r.IsActive);

            if (rule == null)
                return null;

            if (string.IsNullOrWhiteSpace(request.RuleType) ||
                string.IsNullOrWhiteSpace(request.MatchValue) ||
                string.IsNullOrWhiteSpace(request.Classification))
            {
                throw new ArgumentException(
                    "Rule type, match value and classification are required.");
            }

            var ruleType = NormalizeRuleType(request.RuleType);
            var classification = NormalizeClassification(request.Classification);

            if (ruleType == null || classification == null)
                throw new ArgumentException("Invalid rule type or classification.");

            if (string.IsNullOrWhiteSpace(request.MatchValue) ||
                request.MatchValue.Trim().Length > 500)
            {
                throw new ArgumentException("Invalid match value.");
            }

            if (request.Priority < 1)
                throw new ArgumentException("Priority must be at least 1.");

            if (!new[] { "Application", "Website" }
                .Contains(ruleType, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "Rule type must be Application or Website.");
            }

            if (!new[] { "Productive", "Unproductive", "Neutral" }
                .Contains(classification, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "Invalid productivity classification.");
            }

            if (request.Priority < 1)
                throw new ArgumentException("Priority must be at least 1.");

            rule.RuleType = ruleType;
            rule.MatchValue = request.MatchValue.Trim();
            rule.Classification = classification;
            rule.Priority = request.Priority;

            await _context.SaveChangesAsync();

            return new ProductivityRuleDto
            {
                Id = rule.Id,
                RuleType = rule.RuleType,
                MatchValue = rule.MatchValue,
                Classification = rule.Classification,
                Priority = rule.Priority
            };
        }


        public async Task<bool> SaveScreenshotAsync(
    string deviceToken, string windowsUserName,
    UploadScreenshotFormDto request)
        {
            var device = await GetAuthenticatedDeviceAsync(deviceToken);

            if (device == null)
            { 
                Console.WriteLine("SCREENSHOT ERROR: Device authentication failed.");
                return false;
            }

            var mapping = await _context.EmployeeComputerMappings
                .Include(m => m.Employee)
                .FirstOrDefaultAsync(m =>
                    m.ComputerDeviceId == device.Id &&
                    m.IsActive &&
                    m.Employee != null &&
                    m.Employee.IsActive);

            if (mapping == null)
            {
                Console.WriteLine("SCREENSHOT ERROR: No active employee-computer mapping found.");
                return false;
            }

            if (!WindowsIdentityMatcher.IsMatch(
               mapping.WindowsUserName,
               windowsUserName,
               device.MachineName))
            {
                _logger.LogWarning(
                    "Screenshot upload refused. Device={DeviceId}, " +
                    "PresentedUser={PresentedUser}, RegisteredUser={RegisteredUser}",
                    device.Id,
                    windowsUserName,
                    mapping.WindowsUserName);

                return false;
            }

            // Validate file
            const long maxFileSize = 5 * 1024 * 1024; // 5 MB

            if (request.File == null ||
                request.File.Length == 0 ||
                request.File.Length > maxFileSize)
            {
                Console.WriteLine(
                    $"SCREENSHOT ERROR: Invalid file. Size: {request.File?.Length ?? 0}");
                return false;
            }

            var now = DateTime.UtcNow;

            if (request.CapturedAtUtc > now.AddMinutes(5) ||
                request.CapturedAtUtc < now.AddDays(-7))
            {
                Console.WriteLine("SCREENSHOT ERROR: Timestamp is in the future / older than 7 days.");
                return false;
            }

            var screenshotMappings =
    await _context.EmployeeComputerMappings
        .AsNoTracking()
        .Where(m => m.ComputerDeviceId == device.Id)
        .ToListAsync();

            var screenshotOwners = screenshotMappings
                .Where(m =>
                    request.CapturedAtUtc >= m.AssignedAtUtc &&
                    (m.UnassignedAtUtc == null ||
                     request.CapturedAtUtc < m.UnassignedAtUtc.Value) &&
                    WindowsIdentityMatcher.IsMatch(
                        m.WindowsUserName,
                        windowsUserName,
                        device.MachineName))
                .Take(2)
                .ToList();

            if (screenshotOwners.Count != 1)
            {
                _logger.LogWarning(
                    "Screenshot refused for device {DeviceId}: " +
                    "No unique matching historical employee assignment.",
                    device.Id);

                return false;
            }

            var screenshotOwner = screenshotOwners[0];

            // Validate image content type
            var contentType = request.File.ContentType?.ToLowerInvariant();

            if (contentType != "image/jpeg" &&
                contentType != "image/png")
            {
                Console.WriteLine($"SCREENSHOT ERROR: Invalid MIME type: {contentType}");
                {
                    Console.WriteLine("SCREENSHOT ERROR: Actual image signature does not match MIME type.");
                    return false;
                }
            }

            // Verify actual image signature, not just the supplied MIME type
            byte[] header = new byte[8];

            await using (var input = request.File.OpenReadStream())
            {
                int bytesRead = await input.ReadAsync(header.AsMemory(0, 8));

                bool isJpeg =
                    bytesRead >= 3 &&
                    header[0] == 0xFF &&
                    header[1] == 0xD8 &&
                    header[2] == 0xFF;

                bool isPng =
                    bytesRead == 8 &&
                    header[0] == 0x89 &&
                    header[1] == 0x50 &&
                    header[2] == 0x4E &&
                    header[3] == 0x47 &&
                    header[4] == 0x0D &&
                    header[5] == 0x0A &&
                    header[6] == 0x1A &&
                    header[7] == 0x0A;

                if ((contentType == "image/jpeg" && !isJpeg) ||
                    (contentType == "image/png" && !isPng))
                    return false;
            }

            // Generate server-side storage key
            var extension = contentType == "image/png" ? ".png" : ".jpg";

            var fileName =
                $"{request.CapturedAtUtc:HH-mm-ss}_{Guid.NewGuid():N}{extension}";

            var relativeKey = Path.Combine(
              screenshotOwner.EmployeeId.ToString(),
                request.CapturedAtUtc.ToString("yyyy-MM-dd"),
                fileName);

            // Physical storage outside wwwroot
            var storageRoot = Path.Combine(
                Directory.GetCurrentDirectory(),
                "App_Data",
                "EmployeeScreenshots");

            var fullPath = Path.Combine(
                storageRoot,
                relativeKey);

            Directory.CreateDirectory(
                Path.GetDirectoryName(fullPath)!);

            try
            {
                // Save actual image
                await using (var fileStream = new FileStream(
                    fullPath,
                    FileMode.CreateNew,
                    FileAccess.Write,
                    FileShare.None,
                    81920,
                    useAsync: true))
                {
                    await request.File.CopyToAsync(fileStream);
                }

                // Save screenshot metadata
                var screenshot = new EmployeeScreenshot
                {
                    EmployeeId = screenshotOwner.EmployeeId,
                    ComputerDeviceId = device.Id,
                    CapturedAtUtc = request.CapturedAtUtc,
                    StorageKey = relativeKey.Replace('\\', '/'),
                    ContentType = contentType,
                    FileSizeBytes = request.File.Length
                };

                _context.EmployeeScreenshots.Add(screenshot);

                await _context.SaveChangesAsync();

                return true;
            }
            catch
            {
                // Remove physical image if database save fails
                if (File.Exists(fullPath))
                    File.Delete(fullPath);

                throw;
            }
        }

        public async Task<List<EmployeeScreenshotResponseDto>>
    GetEmployeeScreenshotsAsync(int employeeId, DateTime date)
        {
            var (startDate, endDate) = MonitoringDateHelper.GetUtcDayRange(date);

            return await _context.EmployeeScreenshots
                .AsNoTracking()
                .Where(s =>
                    s.EmployeeId == employeeId &&
                    s.CapturedAtUtc >= startDate &&
                    s.CapturedAtUtc < endDate)
                .OrderBy(s => s.CapturedAtUtc)
                .Select(s => new EmployeeScreenshotResponseDto
                {
                    Id = s.Id,
                    CapturedAtUtc = s.CapturedAtUtc,
                    FileSizeBytes = s.FileSizeBytes
                })
                .ToListAsync();
        }

        public async Task<(Stream? FileStream, string? ContentType)?>
          GetScreenshotFileAsync(int screenshotId)
        {
            var screenshot = await _context.EmployeeScreenshots
                .AsNoTracking()
                .FirstOrDefaultAsync(s => s.Id == screenshotId);

            if (screenshot == null)
                return (null, null);

            var storageRoot = Path.GetFullPath(
                Path.Combine(
                    Directory.GetCurrentDirectory(),
                    "App_Data",
                    "EmployeeScreenshots"));

            var storageKey = screenshot.StorageKey.Replace(
                '/',
                Path.DirectorySeparatorChar);

            var fullPath = Path.GetFullPath(
                Path.Combine(storageRoot, storageKey));

            // Prevent directory traversal outside screenshot storage.
            var relativePath = Path.GetRelativePath(storageRoot, fullPath);

            if (relativePath == ".." ||
                relativePath.StartsWith(
                    ".." + Path.DirectorySeparatorChar,
                    StringComparison.Ordinal) ||
                Path.IsPathRooted(relativePath))
            {
                return (null, null);
            }

            if (!System.IO.File.Exists(fullPath))
                return (null, null);

            var stream = new FileStream(
                fullPath,
                FileMode.Open,
                FileAccess.Read,
                FileShare.Read,
                81920,
                useAsync: true);

            return (stream, screenshot.ContentType);
        }

        public async Task<List<ProductivityRuleDto>> GetProductivityRulesAsync()
        {
            return await _context.ProductivityRules
                .Where(r => r.IsActive)
                .OrderByDescending(r => r.Priority)
                .Select(r => new ProductivityRuleDto
                {
                    Id = r.Id,
                    RuleType = r.RuleType,
                    MatchValue = r.MatchValue,
                    Classification = r.Classification,
                    Priority = r.Priority
                })
                .ToListAsync();
        }

        public async Task<ProductivityRuleDto> CreateProductivityRuleAsync(
    ProductivityRuleDto request)
        {
            if (string.IsNullOrWhiteSpace(request.RuleType) ||
                string.IsNullOrWhiteSpace(request.MatchValue) ||
                string.IsNullOrWhiteSpace(request.Classification))
            {
                throw new ArgumentException(
                    "Rule type, match value and classification are required.");
            }

            var ruleType = NormalizeRuleType(request.RuleType);
            var classification = NormalizeClassification(request.Classification);

            if (ruleType == null || classification == null)
                throw new ArgumentException("Invalid rule type or classification.");

            if (string.IsNullOrWhiteSpace(request.MatchValue) ||
                request.MatchValue.Trim().Length > 500)
            {
                throw new ArgumentException("Invalid match value.");
            }

            if (request.Priority < 1)
                throw new ArgumentException("Priority must be at least 1.");

            if (!new[] { "Application", "Website" }
                .Contains(ruleType, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "Rule type must be Application or Website.");
            }

            if (!new[] { "Productive", "Unproductive", "Neutral" }
                .Contains(classification, StringComparer.OrdinalIgnoreCase))
            {
                throw new ArgumentException(
                    "Invalid productivity classification.");
            }

            if (request.Priority < 1)
                throw new ArgumentException("Priority must be at least 1.");

            var duplicateExists = await _context.ProductivityRules
                .AnyAsync(x =>
                   x.IsActive &&
                   x.RuleType == ruleType &&
                   x.MatchValue == request.MatchValue.Trim());

            if (duplicateExists)
                throw new ArgumentException("This productivity rule already exists.");

            var rule = new ProductivityRule
            {
                RuleType = ruleType,
                MatchValue = request.MatchValue.Trim(),
                Classification = classification,
                Priority = request.Priority,
                IsActive = true,
                CreatedAtUtc = DateTime.UtcNow
            };

            _context.ProductivityRules.Add(rule);

            await _context.SaveChangesAsync();

            return new ProductivityRuleDto
            {
                Id = rule.Id,
                RuleType = rule.RuleType,
                MatchValue = rule.MatchValue,
                Classification = rule.Classification,
                Priority = rule.Priority
            };
        }

        //delete productivity rule soft delete
        public async Task<bool> DeleteProductivityRuleAsync(int id)
        {
            var rule = await _context.ProductivityRules
                .FirstOrDefaultAsync(r => r.Id == id);

            if (rule == null)
                return false;

            _context.ProductivityRules.Remove(rule);

            await _context.SaveChangesAsync();

            return true;
        }
        // ------------------------------------------------
        // DEVICE AUTHENTICATION
        // ------------------------------------------------


        private static string HashTokenSha256(string token)
        {
            var bytes = System.Text.Encoding.UTF8.GetBytes(token);
            var hash = SHA256.HashData(bytes);
            return Convert.ToHexString(hash);
        }

        // In RegisterComputerAsync:device.DeviceAccessTokenHash = HashTokenSha256(accessToken);

        // In GetAuthenticatedDeviceAsync (1000x faster - direct SQL lookup!):
        private async Task<ComputerDevice?> GetAuthenticatedDeviceAsync(string deviceToken)
        {
            if (string.IsNullOrWhiteSpace(deviceToken)) return null;
            var tokenHash = HashTokenSha256(deviceToken);

            return await _context.ComputerDevices
                .FirstOrDefaultAsync(d =>
                    d.IsActive &&
                    d.DeviceAccessTokenHash == tokenHash &&
                    d.DeviceAccessTokenExpiresAtUtc > DateTime.UtcNow);
        }


        // uses 150ms of heavy CPU per check to stop password crackers,per request (taking 5+ seconds of 100% CPU for a single screenshot!). 
        /*  private async Task<ComputerDevice?> GetAuthenticatedDeviceAsync(
              string deviceToken)
          {
              if (string.IsNullOrWhiteSpace(deviceToken))
                  return null;

              var devices = await _context.ComputerDevices
                  .Where(d =>
                      d.IsActive &&
                      d.DeviceAccessTokenHash != null &&
                      d.DeviceAccessTokenExpiresAtUtc > DateTime.UtcNow)
                  .ToListAsync();

              foreach (var device in devices)
              {
                  if (BCrypt.Net.BCrypt.Verify(
                      deviceToken,
                      device.DeviceAccessTokenHash))
                      return device;
              }

              return null;
          } */

        // ------------------------------------------------
        // DEVICE HEARTBEAT
        // ------------------------------------------------

        public async Task<bool> HeartbeatAsync(
            string deviceToken,
            ComputerHeartbeatDto request)
        {
            var device = await GetAuthenticatedDeviceAsync(deviceToken);

            if (device == null)
                return false;

            var mappingExists = await _context.EmployeeComputerMappings
                .AnyAsync(m =>
                    m.ComputerDeviceId == device.Id &&
                    m.IsActive &&
                    m.Employee != null &&
                    m.Employee.IsActive);

            if (!mappingExists)
                return false;

            device.LastHeartbeatUtc = DateTime.UtcNow;

            await _context.SaveChangesAsync();

            return true;
        }

        // ------------------------------------------------
        // CLIENT AGENT STATUS
        // ------------------------------------------------

        public async Task<ClientStatusDto?> UpdateClientStatusAsync(
     string deviceToken,
     string windowsUserName,
     ClientStatusDto request)
        {
            var device = await GetAuthenticatedDeviceAsync(deviceToken);

            if (device == null)
                return null;

            var mapping = await _context.EmployeeComputerMappings
                .FirstOrDefaultAsync(m =>
                    m.ComputerDeviceId == device.Id &&
                    m.IsActive &&
                    m.Employee != null &&
                    m.Employee.IsActive);

            if (mapping == null)
                return null;

            // Validate the identity provided by AgentService.
            // Never trust the username supplied in the JSON body.
            if (!WindowsIdentityMatcher.IsMatch(
                    mapping.WindowsUserName,
                    windowsUserName,
                    device.MachineName))
            {
                _logger.LogWarning(
                    "Client status refused. Device={DeviceId}, " +
                    "PresentedUser={PresentedUser}, RegisteredUser={RegisteredUser}",
                    device.Id,
                    windowsUserName,
                    mapping.WindowsUserName);

                return null;
            }

            if (request.IsClientAgentRunning)
            {
                device.LastClientHeartbeatUtc = DateTime.UtcNow;

                device.ClientAgentVersion =
                    request.ClientAgentVersion;
            }

            await _context.SaveChangesAsync();

            return new ClientStatusDto
            {
                IsClientAgentRunning = request.IsClientAgentRunning,
                WindowsUserName = mapping.WindowsUserName,
                ClientAgentVersion = device.ClientAgentVersion,
                LastClientHeartbeatUtc = device.LastClientHeartbeatUtc
            };
        }

        // ------------------------------------------------
        // ACTIVITY INGESTION
        // ------------------------------------------------

        public async Task<EmployeeActivityBatchResultDto?> SaveActivitiesAsync(
     string deviceToken, string windowsUserName,
     EmployeeActivityBatchDto request)
        {
            var device = await GetAuthenticatedDeviceAsync(deviceToken);

            if (device == null)
                return null;

            var mapping = await _context.EmployeeComputerMappings
                .Include(m => m.Employee)
                .FirstOrDefaultAsync(m =>
                    m.ComputerDeviceId == device.Id &&
                    m.IsActive &&
                    m.Employee != null &&
                    m.Employee.IsActive);

            if (mapping == null)
                return null;

            if (!WindowsIdentityMatcher.IsMatch(mapping.WindowsUserName,windowsUserName, device.MachineName))
            {
                _logger.LogWarning(
                    "Activity upload refused. Device={DeviceId}, " +
                    "PresentedUser={PresentedUser}, RegisteredUser={RegisteredUser}",
                    device.Id,
                    windowsUserName,
                    mapping.WindowsUserName);

                return null;
            }

            if (request?.Activities == null ||
                request.Activities.Count == 0 ||
                request.Activities.Count > 500)
            {
                throw new ArgumentException(
                    "Activity batch must contain between 1 and 500 records.");
            }

            var now = DateTime.UtcNow;
            var minimumAllowedTime = now.AddDays(-7);
            var maximumAllowedTime = now.AddMinutes(5);

            var deviceMappings = await _context.EmployeeComputerMappings
            .AsNoTracking()
            .Where(m => m.ComputerDeviceId == device.Id)
            .ToListAsync();

            var results = new List<EmployeeActivityItemResultDto>();
            var activitiesToSave = new List<EmployeeActivityLog>();

            // Prevent the same event ID appearing multiple times in one batch.
            var seenIds = new HashSet<Guid>();

            foreach (var activity in request.Activities)
            {
                var result = new EmployeeActivityItemResultDto
                {
                    ClientEventId = activity.ClientEventId
                };

                results.Add(result);

                if (activity.ClientEventId == Guid.Empty)
                {
                    result.Status = "Rejected";
                    result.ErrorMessage = "Client event ID cannot be empty.";
                    continue;
                }

                if (!seenIds.Add(activity.ClientEventId))
                {
                    result.Status = "Duplicate";
                    result.ErrorMessage = "Event ID was already included in this batch.";
                    continue;
                }

                var activityType = activity.ActivityType?.Trim();

                if (string.IsNullOrWhiteSpace(activityType))
                {
                    result.Status = "Rejected";
                    result.ErrorMessage = "Activity type is required.";
                    continue;
                }

                var canonicalType = activityType.ToLowerInvariant() switch
                {
                    "applicationusage" => "ApplicationUsage",
                    "websitevisit" => "WebsiteVisit",
                    "idle" => "Idle",
                    "active" => "Active",
                    _ => null
                };

                if (canonicalType == null)
                {
                    result.Status = "Rejected";
                    result.ErrorMessage = "Unsupported activity type.";
                    continue;
                }

                if (activity.StartedAtUtc == default ||
                    activity.EndedAtUtc == null)
                {
                    result.Status = "Rejected";
                    result.ErrorMessage = "Start and end timestamps are required.";
                    continue;
                }

                var startedAtUtc = activity.StartedAtUtc;
                var endedAtUtc = activity.EndedAtUtc.Value;

                if (startedAtUtc.Kind != DateTimeKind.Utc ||
                    endedAtUtc.Kind != DateTimeKind.Utc)
                {
                    result.Status = "Rejected";
                    result.ErrorMessage = "Activity timestamps must be UTC.";
                    continue;
                }

                if (startedAtUtc < minimumAllowedTime ||
                    endedAtUtc > maximumAllowedTime)
                {
                    result.Status = "Rejected";
                    result.ErrorMessage = "Activity timestamp is outside the allowed range.";
                    continue;
                }

                if (endedAtUtc <= startedAtUtc)
                {
                    result.Status = "Rejected";
                    result.ErrorMessage = "Activity end time must be after start time.";
                    continue;
                }

                var duration = (endedAtUtc - startedAtUtc).TotalSeconds;

                if (duration <= 0 || duration > 86400)
                {
                    result.Status = "Rejected";
                    result.ErrorMessage = "Activity duration must be between 1 second and 24 hours.";
                    continue;
                }

                var matchingOwners = deviceMappings
                .Where(m =>
                   startedAtUtc >= m.AssignedAtUtc &&
                   (m.UnassignedAtUtc == null ||
                 endedAtUtc <= m.UnassignedAtUtc.Value) &&
               WindowsIdentityMatcher.IsMatch(m.WindowsUserName,windowsUserName,device.MachineName))
            .Take(2)
            .ToList();

                if (matchingOwners.Count != 1)
                {
                    result.Status = "Rejected";
                    result.ErrorMessage =
                        "No unique matching employee assignment existed " +
                        "for this activity interval.";

                    continue;
                }

                var owner = matchingOwners[0];

                if (canonicalType == "WebsiteVisit" &&
                    string.IsNullOrWhiteSpace(activity.WebsiteUrl))
                {
                    result.Status = "Rejected";
                    result.ErrorMessage = "Website URL is required for website activity.";
                    continue;
                }



                // Preserve intervals even if Windows could not identify the process.
                var applicationName = LimitText(activity.ApplicationName, 255);
                var windowTitle = LimitText(activity.WindowTitle, 1000);
                var websiteUrl = LimitText(activity.WebsiteUrl, 2048);

                if (canonicalType == "ApplicationUsage" &&
                    string.IsNullOrWhiteSpace(applicationName))
                {
                    applicationName = "Unknown";
                }

                activitiesToSave.Add(new EmployeeActivityLog
                {
                    ClientEventId = activity.ClientEventId,
                    EmployeeId = owner.EmployeeId,
                    ComputerDeviceId = device.Id,
                    ActivityType = canonicalType,
                    ApplicationName = applicationName,
                    WindowTitle = windowTitle,
                    WebsiteUrl = websiteUrl,
                    StartedAtUtc = startedAtUtc,
                    EndedAtUtc = endedAtUtc,
                    DurationSeconds = Math.Max(
                        1,
                        (int)Math.Round(
                            duration,
                            MidpointRounding.AwayFromZero)),
                    ProductivityCategory = "Unclassified"
                });
            }

            // Find events already stored on the server.
            var candidateIds = activitiesToSave
                .Select(x => x.ClientEventId)
                .ToList();

            var existingIds = candidateIds.Count == 0
                ? new HashSet<Guid>()
                : (await _context.EmployeeActivityLogs
                    .Where(x =>
                        x.ComputerDeviceId == device.Id &&
                        candidateIds.Contains(x.ClientEventId))
                    .Select(x => x.ClientEventId)
                    .ToListAsync())
                    .ToHashSet();

            var newActivities = activitiesToSave
                .Where(x => !existingIds.Contains(x.ClientEventId))
                .ToList();

            // Mark existing events as duplicates.
            foreach (var result in results.Where(x => x.Status == string.Empty))
            {
                if (existingIds.Contains(result.ClientEventId))
                {
                    result.Status = "Duplicate";
                    result.ErrorMessage = null;
                }
            }

            // Classify valid, new events.
            if (newActivities.Count > 0)
            {
                var rules = await _context.ProductivityRules
                    .Where(x => x.IsActive)
                    .OrderByDescending(x => x.Priority)
                    .ThenBy(x => x.Id)
                    .ToListAsync();

                foreach (var activity in newActivities)
                {
                    activity.ProductivityCategory =
                        ClassifyActivity(activity, rules);
                }

                _context.EmployeeActivityLogs.AddRange(newActivities);

                // Do not swallow database errors. If saving fails, the API must
                // return an error so the client retains the pending batch.
                await _context.SaveChangesAsync();
            }

            // Mark newly saved events as accepted.
            var acceptedIds = newActivities
                .Select(x => x.ClientEventId)
                .ToHashSet();

            foreach (var result in results.Where(x => x.Status == string.Empty))
            {
                if (acceptedIds.Contains(result.ClientEventId))
                {
                    result.Status = "Accepted";
                    result.ErrorMessage = null;
                }
            }

            return new EmployeeActivityBatchResultDto
            {
                AcceptedCount = results.Count(x => x.Status == "Accepted"),
                DuplicateCount = results.Count(x => x.Status == "Duplicate"),
                RejectedCount = results.Count(x => x.Status == "Rejected"),
                Results = results
            };
        }

        public async Task<MonitoringConfigDto?> GetDeviceMonitoringConfigAsync(string deviceToken)
        {
            var device = await GetAuthenticatedDeviceAsync(deviceToken);

            if (device == null)
                return null;

            var hasActiveMapping = await _context.EmployeeComputerMappings
                .AnyAsync(m =>
                    m.ComputerDeviceId == device.Id &&
                    m.IsActive &&
                    m.Employee != null &&
                    m.Employee.IsActive);

            if (!hasActiveMapping)
                return null;

            return await GetMonitoringConfigAsync(device.Id);
        }

        private static string ClassifyActivity(EmployeeActivityLog activity, List<ProductivityRule> rules)
        {
            foreach (var rule in rules)
            {
                if (rule.RuleType.Equals(
                    "Application",
                    StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(activity.ApplicationName))
                        continue;

                    var applicationName = Path.GetFileName(
                        activity.ApplicationName.Trim());

                    var matchValue = Path.GetFileName(
                        rule.MatchValue.Trim());

                    if (applicationName.Equals(
                        matchValue,
                        StringComparison.OrdinalIgnoreCase))
                    {
                        return rule.Classification;
                    }
                }

                else if (rule.RuleType.Equals(
                    "Website",
                    StringComparison.OrdinalIgnoreCase))
                {
                    if (string.IsNullOrWhiteSpace(activity.WebsiteUrl))
                        continue;

                    if (WebsiteMatches(activity.WebsiteUrl,rule.MatchValue))
                    {
                        return rule.Classification;
                    }
                }
            }

            return "Unclassified";
        }

        private static string? LimitText(string? value, int maxLength)
        {
            if (string.IsNullOrWhiteSpace(value))
                return null;

            value = value.Trim();

            if (value.Length <= maxLength)
                return value;

            var length = maxLength;

            if (char.IsHighSurrogate(value[length - 1]))
                length--;

            return value[..length];
        }

        private static bool WebsiteMatches(string websiteUrl,string ruleValue)
        {
            if (!Uri.TryCreate(
                websiteUrl,
                UriKind.Absolute,
                out var activityUri))
            {
                return false;
            }

            var normalizedRule = ruleValue.Trim()
                .TrimEnd('.')
                .ToLowerInvariant();

            string ruleHost;

            if (Uri.TryCreate(
                normalizedRule.Contains("://")
                    ? normalizedRule
                    : $"https://{normalizedRule}",
                UriKind.Absolute,
                out var ruleUri))
            {
                ruleHost = ruleUri.Host;
            }
            else
            {
                return false;
            }

            var activityHost = activityUri.Host
                .TrimEnd('.')
                .ToLowerInvariant();

            // Exact domain or a genuine subdomain.
            return activityHost == ruleHost ||
                   activityHost.EndsWith("." + ruleHost,
                       StringComparison.OrdinalIgnoreCase);
        }



        public async Task<EnrollComputerResponseDto?> EnrollComputerAsync(
    EnrollComputerRequestDto request)
        {
            if (request.EmployeeId <= 0 ||
                string.IsNullOrWhiteSpace(request.WindowsUserName))
            {
                throw new ArgumentException(
                    "Employee ID and Windows username are required.");
            }

            var employee = await _context.Employees
                .FirstOrDefaultAsync(e =>
                    e.Id == request.EmployeeId &&
                    e.IsActive);

            if (employee == null)
                return null;

            // Generate a cryptographically secure, one-time enrollment token.
            var enrollmentToken =
                "BIO-" + Convert.ToHexString(
                    RandomNumberGenerator.GetBytes(32));

            // Store only the BCrypt hash.
            var tokenHash =
                BCrypt.Net.BCrypt.HashPassword(enrollmentToken);

            var expiresAtUtc = DateTime.UtcNow.AddHours(24);

            var enrollment = new PendingComputerEnrollment
            {
                EmployeeId = employee.Id,
                WindowsUserName = request.WindowsUserName.Trim(),
                EnrollmentTokenHash = tokenHash,
                CreatedAtUtc = DateTime.UtcNow,
                ExpiresAtUtc = expiresAtUtc,
                IsUsed = false
            };

            _context.PendingComputerEnrollments.Add(enrollment);

            await _context.SaveChangesAsync();

            // Return the original token only once.
            return new EnrollComputerResponseDto
            {
                EnrollmentId = enrollment.Id,
                EnrollmentToken = enrollmentToken,
                ExpiresAtUtc = expiresAtUtc
            };
        }

        private static string? NormalizeRuleType(string? value)
        {
            if (string.Equals(value?.Trim(), "Application",
                StringComparison.OrdinalIgnoreCase))
                return "Application";

            if (string.Equals(value?.Trim(), "Website",
                StringComparison.OrdinalIgnoreCase))
                return "Website";

            return null;
        }

        private static string? NormalizeClassification(string? value)
        {
            if (string.Equals(value?.Trim(), "Productive",
                StringComparison.OrdinalIgnoreCase))
                return "Productive";

            if (string.Equals(value?.Trim(), "Unproductive",
                StringComparison.OrdinalIgnoreCase))
                return "Unproductive";

            if (string.Equals(value?.Trim(), "Neutral",
                StringComparison.OrdinalIgnoreCase))
                return "Neutral";

            return null;
        }

        public async Task<EmployeePerformanceSummaryDto> GetEmployeeShiftPerformanceAsync(int employeeId, DateTime date)
        {
            var startUtc = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
            var endUtc = startUtc.AddDays(1);

            // ── Resolve the employee's actual shift ───────────────────────────────
            var employee = await _context.Employees
                .AsNoTracking()
                .Include(e => e.Shift)
                .FirstOrDefaultAsync(e => e.Id == employeeId);

            // Fall back to 8-hour default only if no shift is assigned.
            int totalShiftSeconds;
            string shiftStatus = "NotStarted";

            if (employee?.Shift != null)
            {
                var shift = employee.Shift;

                // Calculate shift duration from StartTime and EndTime.
                // Handle overnight shifts (e.g. 22:00 → 06:00).
                var shiftStart = shift.StartTime.ToTimeSpan();
                var shiftEnd = shift.EndTime.ToTimeSpan();

                double shiftHours = shiftEnd > shiftStart
                    ? (shiftEnd - shiftStart).TotalHours          // same-day shift
                    : (TimeSpan.FromHours(24) - shiftStart + shiftEnd).TotalHours; // overnight

                // FullDayMinHours is the contractual working hours for a full day.
                // Use it as the denominator for the productivity score.
                totalShiftSeconds = (int)(shift.FullDayMinHours * 3600);

                // Determine shift status based on current time vs. shift window.
                var nowLocal = DateTime.Now.TimeOfDay;
                if (date.Date == DateTime.Today)
                {
                    if (nowLocal < shiftStart)
                        shiftStatus = "NotStarted";
                    else if (nowLocal >= shiftEnd && shiftEnd > shiftStart)
                        shiftStatus = "Completed";
                    else
                        shiftStatus = "InProgress";
                }
                else
                {
                    shiftStatus = "Completed"; // Historical date — always completed.
                }
            }
            else
            {
                // No shift assigned; use 8-hour default.
                totalShiftSeconds = 28800;
                shiftStatus = "Completed";
            }

            // ── Load completed activity intervals for the day ─────────────────────
            var logs = await _context.EmployeeActivityLogs
                .AsNoTracking()
                .Where(x =>
                    x.EmployeeId == employeeId &&
                    x.StartedAtUtc >= startUtc &&
                    x.StartedAtUtc < endUtc &&
                    x.EndedAtUtc != null)
                .Select(x => new
                {
                    x.ActivityType,
                    x.ApplicationName,
                    x.WebsiteUrl,
                    x.DurationSeconds,
                    x.ProductivityCategory
                })
                .ToListAsync();

            // Idle is calculated separately.
            var idleLogs = logs
                .Where(x =>
                    string.Equals(x.ActivityType, "Idle", StringComparison.OrdinalIgnoreCase))
                .ToList();

            var nonIdleLogs = logs
                .Where(x =>
                    !string.Equals(x.ActivityType, "Idle", StringComparison.OrdinalIgnoreCase))
                .ToList();

            int productiveSeconds = nonIdleLogs
                .Where(x => string.Equals(x.ProductivityCategory, "Productive", StringComparison.OrdinalIgnoreCase))
                .Sum(x => x.DurationSeconds);

            int unproductiveSeconds = nonIdleLogs
                .Where(x => string.Equals(x.ProductivityCategory, "Unproductive", StringComparison.OrdinalIgnoreCase))
                .Sum(x => x.DurationSeconds);

            int neutralSeconds = nonIdleLogs
                .Where(x => string.Equals(x.ProductivityCategory, "Neutral", StringComparison.OrdinalIgnoreCase))
                .Sum(x => x.DurationSeconds);

            int idleSeconds = idleLogs.Sum(x => x.DurationSeconds);

            // Build top application and website usage.
            var applicationUsage = nonIdleLogs
                .Where(x => !string.IsNullOrWhiteSpace(x.ApplicationName))
                .GroupBy(x => x.ApplicationName!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new TopUsageItemDto
                {
                    Name = g.Key,
                    Type = "Application",
                    DurationSeconds = g.Sum(x => x.DurationSeconds)
                });

            var websiteUsage = nonIdleLogs
                .Where(x => !string.IsNullOrWhiteSpace(x.WebsiteUrl))
                .GroupBy(x => x.WebsiteUrl!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new TopUsageItemDto
                {
                    Name = g.Key,
                    Type = "Website",
                    DurationSeconds = g.Sum(x => x.DurationSeconds)
                });

            var topUsage = applicationUsage
                .Concat(websiteUsage)
                .OrderByDescending(x => x.DurationSeconds)
                .Take(10)
                .ToList();

            // Productivity score = productive seconds / total shift seconds × 100.
            double productivityScore = totalShiftSeconds > 0
                ? Math.Round((double)productiveSeconds / totalShiftSeconds * 100, 2)
                : 0;

            return new EmployeePerformanceSummaryDto
            {
                EmployeeId = employeeId,
                Date = startUtc,
                ShiftStatus = shiftStatus,
                TotalShiftSeconds = totalShiftSeconds,
                ProductiveSeconds = productiveSeconds,
                UnproductiveSeconds = unproductiveSeconds,
                NeutralSeconds = neutralSeconds,
                IdleSeconds = idleSeconds,
                ProductivityScorePercentage = productivityScore,
                TopApplicationsAndWebsites = topUsage
            };
        }

        // ── Employee Activity Log (admin read) ────────────────────────────────────

        public async Task<List<EmployeeActivityLogDto>> GetEmployeeActivitiesAsync(
            int employeeId, DateTime date)
        {
            var startUtc = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
            var endUtc = startUtc.AddDays(1);

            var logs = await _context.EmployeeActivityLogs
                .AsNoTracking()
                .Where(x =>
                    x.EmployeeId == employeeId &&
                    x.StartedAtUtc >= startUtc &&
                    x.StartedAtUtc < endUtc)
                .OrderBy(x => x.StartedAtUtc)
                .Select(x => new EmployeeActivityLogDto
                {
                    Id = x.Id,
                    ActivityType = x.ActivityType,
                    ApplicationName = x.ApplicationName,
                    WindowTitle = x.WindowTitle,
                    WebsiteUrl = x.WebsiteUrl,
                    StartedAtUtc = x.StartedAtUtc,
                    EndedAtUtc = x.EndedAtUtc,
                    DurationSeconds = x.DurationSeconds,
                    ProductivityCategory = x.ProductivityCategory
                })
                .ToListAsync();

            return logs;
        }

        // ── Employee Timeline ─────────────────────────────────────────────────────

        public async Task<EmployeeTimelineDto> GetEmployeeTimelineAsync(
            int employeeId, DateTime date)
        {
            var startUtc = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
            var endUtc = startUtc.AddDays(1);

            // Activity events
            var activities = await _context.EmployeeActivityLogs
                .AsNoTracking()
                .Where(x =>
                    x.EmployeeId == employeeId &&
                    x.StartedAtUtc >= startUtc &&
                    x.StartedAtUtc < endUtc &&
                    x.EndedAtUtc != null)
                .OrderBy(x => x.StartedAtUtc)
                .ToListAsync();

            // Screenshot events
            var screenshots = await _context.EmployeeScreenshots
                .AsNoTracking()
                .Where(x =>
                    x.EmployeeId == employeeId &&
                    x.CapturedAtUtc >= startUtc &&
                    x.CapturedAtUtc < endUtc)
                .OrderBy(x => x.CapturedAtUtc)
                .ToListAsync();

            var events = new List<EmployeeTimelineEventDto>();

            // Map activities to timeline events
            foreach (var a in activities)
            {
                var title = a.ActivityType == "Idle"
                    ? "Idle"
                    : !string.IsNullOrWhiteSpace(a.WebsiteUrl)
                        ? a.WebsiteUrl
                        : a.ApplicationName ?? "Unknown";

                events.Add(new EmployeeTimelineEventDto
                {
                    OccurredAtUtc = a.StartedAtUtc,
                    EventType = a.ActivityType,
                    Title = title,
                    Description = a.WindowTitle,
                    DurationSeconds = a.DurationSeconds,
                    ApplicationName = a.ApplicationName,
                    WebsiteUrl = a.WebsiteUrl
                });
            }

            // Map screenshots to timeline events
            foreach (var s in screenshots)
            {
                events.Add(new EmployeeTimelineEventDto
                {
                    OccurredAtUtc = s.CapturedAtUtc,
                    EventType = "Screenshot",
                    Title = "Screenshot captured",
                    ScreenshotId = s.Id
                });
            }

            return new EmployeeTimelineDto
            {
                EmployeeId = employeeId,
                Date = startUtc,
                Events = events.OrderBy(e => e.OccurredAtUtc).ToList()
            };
        }

        // ── Employee Usage Summary ────────────────────────────────────────────────

        public async Task<EmployeeUsageSummaryDto> GetEmployeeUsageSummaryAsync(
            int employeeId, DateTime date)
        {
            var startUtc = DateTime.SpecifyKind(date.Date, DateTimeKind.Utc);
            var endUtc = startUtc.AddDays(1);

            var logs = await _context.EmployeeActivityLogs
       .AsNoTracking()
       .Where(x =>
           x.EmployeeId == employeeId &&
           x.StartedAtUtc >= startUtc &&
           x.StartedAtUtc < endUtc &&
           x.EndedAtUtc != null &&
           x.ActivityType != "Idle")
       .ToListAsync();

            var apps = logs
                .Where(x => !string.IsNullOrWhiteSpace(x.ApplicationName))
                .GroupBy(x => x.ApplicationName!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new TopUsageItemDto
                {
                    Name = g.Key,
                    Type = "Application",
                    DurationSeconds = g.Sum(x => x.DurationSeconds)
                })
                .OrderByDescending(x => x.DurationSeconds)
                .ToList();

            var sites = logs
                .Where(x => !string.IsNullOrWhiteSpace(x.WebsiteUrl))
                .GroupBy(x => x.WebsiteUrl!.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => new TopUsageItemDto
                {
                    Name = g.Key,
                    Type = "Website",
                    DurationSeconds = g.Sum(x => x.DurationSeconds)
                })
                .OrderByDescending(x => x.DurationSeconds)
                .ToList();

            return new EmployeeUsageSummaryDto
            {
                EmployeeId = employeeId,
                Date = startUtc,
                Applications = apps,
                Websites = sites
            };
        }

        // ── Employee Dashboard (date range) ───────────────────────────────────────

        public async Task<EmployeeMonitoringDashboardDto> GetEmployeeDashboardAsync(
            int employeeId, DateTime from, DateTime to)
        {
            var employee = await _context.Employees
                .AsNoTracking()
                .Include(e => e.Shift)
                .FirstOrDefaultAsync(e => e.Id == employeeId);

            if (employee == null)
            {
                return new EmployeeMonitoringDashboardDto { EmployeeId = employeeId };
            }

            var fromUtc = DateTime.SpecifyKind(from.Date, DateTimeKind.Utc);
            var toUtc = DateTime.SpecifyKind(to.Date.AddDays(1), DateTimeKind.Utc);

            var allLogs = await _context.EmployeeActivityLogs
                .AsNoTracking()
                .Where(x =>
                    x.EmployeeId == employeeId &&
                    x.StartedAtUtc >= fromUtc &&
                    x.StartedAtUtc < toUtc &&
                    x.EndedAtUtc != null)
                .ToListAsync();

            int totalShiftSeconds = employee.Shift != null
                ? (int)(employee.Shift.FullDayMinHours * 3600)
                : 28800;

            // Build a daily summary for each date in range.
            var dailySummaries = new List<EmployeePerformanceSummaryDto>();

            for (var d = fromUtc; d < toUtc; d = d.AddDays(1))
            {
                var dayEnd = d.AddDays(1);
                var dayLogs = allLogs
                    .Where(x => x.StartedAtUtc >= d && x.StartedAtUtc < dayEnd)
                    .ToList();

                var idle = dayLogs
                    .Where(x => string.Equals(x.ActivityType, "Idle", StringComparison.OrdinalIgnoreCase))
                    .Sum(x => x.DurationSeconds);

                var productive = dayLogs
                    .Where(x =>
                        !string.Equals(x.ActivityType, "Idle", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(x.ProductivityCategory, "Productive", StringComparison.OrdinalIgnoreCase))
                    .Sum(x => x.DurationSeconds);

                var unproductive = dayLogs
                    .Where(x =>
                        !string.Equals(x.ActivityType, "Idle", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(x.ProductivityCategory, "Unproductive", StringComparison.OrdinalIgnoreCase))
                    .Sum(x => x.DurationSeconds);

                var neutral = dayLogs
                    .Where(x =>
                        !string.Equals(x.ActivityType, "Idle", StringComparison.OrdinalIgnoreCase) &&
                        string.Equals(x.ProductivityCategory, "Neutral", StringComparison.OrdinalIgnoreCase))
                    .Sum(x => x.DurationSeconds);

                double score = totalShiftSeconds > 0
                    ? Math.Round((double)productive / totalShiftSeconds * 100, 2)
                    : 0;

                dailySummaries.Add(new EmployeePerformanceSummaryDto
                {
                    EmployeeId = employeeId,
                    Date = d,
                    TotalShiftSeconds = totalShiftSeconds,
                    ProductiveSeconds = productive,
                    UnproductiveSeconds = unproductive,
                    NeutralSeconds = neutral,
                    IdleSeconds = idle,
                    ProductivityScorePercentage = score,
                    TopApplicationsAndWebsites = new List<TopUsageItemDto>()
                });
            }

            return new EmployeeMonitoringDashboardDto
            {
                EmployeeId = employeeId,
                EmployeeName = employee.FullName ?? string.Empty,
                EmployeeCode = employee.EmployeeCode,
                Department = employee.Department ?? string.Empty,
                ShiftName = employee.Shift?.Name ?? "No Shift",
                FromDate = fromUtc,
                ToDate = toUtc.AddDays(-1),
                DailyPerformance = dailySummaries
            };
        }

        // ── Devices ───────────────────────────────────────────────────────────────

        public async Task<List<ComputerDeviceDto>> GetDevicesAsync()
        {
            var devices = await _context.ComputerDevices
                .AsNoTracking()
                .Include(d => d.EmployeeMappings)
                    .ThenInclude(m => m.Employee)
                .Where(d => d.IsActive)
                .OrderBy(d => d.MachineName)
                .ToListAsync();

            return devices.Select(d =>
            {
                var activeMapping = d.EmployeeMappings.FirstOrDefault(m => m.IsActive);
                return new ComputerDeviceDto
                {
                    Id = d.Id,
                    MachineName = d.MachineName,
                    MacAddress = d.MacAddress,
                    OperatingSystem = d.OperatingSystem,
                    IsActive = d.IsActive,
                    RegisteredAtUtc = d.RegisteredAtUtc,
                    LastHeartbeatUtc = d.LastHeartbeatUtc,
                    LastClientHeartbeatUtc = d.LastClientHeartbeatUtc,
                    ClientAgentVersion = d.ClientAgentVersion,
                    AssignedEmployeeId = activeMapping?.EmployeeId,
                    AssignedEmployeeName = activeMapping?.Employee?.FullName,
                    WindowsUserName = activeMapping?.WindowsUserName
                };
            }).ToList();
        }

        public async Task<bool> DeactivateDeviceAsync(int deviceId)
        {
            var device = await _context.ComputerDevices
                .Include(d => d.EmployeeMappings)
                .FirstOrDefaultAsync(d => d.Id == deviceId && d.IsActive);

            if (device == null) return false;

            device.IsActive = false;

            foreach (var mapping in device.EmployeeMappings.Where(m => m.IsActive))
            {
                mapping.IsActive = false;
                mapping.UnassignedAtUtc = DateTime.UtcNow;
            }

            await _context.SaveChangesAsync();
            return true;
        }

        // ── Monitoring Config ─────────────────────────────────────────────────────

        public async Task<MonitoringConfigDto> GetMonitoringConfigAsync(int? deviceId)
        {
            // Try device-specific config first; fall back to global default.
            var config = deviceId.HasValue
         ? await _context.MonitoringConfigs
         .AsNoTracking()
         .FirstOrDefaultAsync(c => c.ComputerDeviceId == deviceId)
         ?? await _context.MonitoringConfigs
             .AsNoTracking()
             .FirstOrDefaultAsync(c => c.ComputerDeviceId == null)
         : await _context.MonitoringConfigs
         .AsNoTracking()
         .FirstOrDefaultAsync(c => c.ComputerDeviceId == null);

            if (config == null)
            {
                // Return built-in defaults if no config row exists.
                return new MonitoringConfigDto
                {
                    ComputerDeviceId = deviceId
                };
            }

            return MapConfigToDto(config);
        }

        public async Task<MonitoringConfigDto> UpsertMonitoringConfigAsync(MonitoringConfigDto request)
        {
            var existing = await _context.MonitoringConfigs
                .FirstOrDefaultAsync(c => c.ComputerDeviceId == request.ComputerDeviceId);

            if (existing == null)
            {
                existing = new Domain.Entities.MonitoringConfig
                {
                    ComputerDeviceId = request.ComputerDeviceId,
                    CreatedAtUtc = DateTime.UtcNow
                };
                _context.MonitoringConfigs.Add(existing);
            }
            else
            {
                existing.UpdatedAtUtc = DateTime.UtcNow;
            }

            existing.ScreenshotIntervalSeconds = request.ScreenshotIntervalSeconds;
            existing.ScreenshotJpegQuality = request.ScreenshotJpegQuality;
            existing.ActivityPollIntervalSeconds = request.ActivityPollIntervalSeconds;
            existing.MinIntervalDurationSeconds = request.MinIntervalDurationSeconds;
            existing.IdleThresholdSeconds = request.IdleThresholdSeconds;
            existing.ActivityUploadIntervalSeconds = request.ActivityUploadIntervalSeconds;
            existing.ActivityUploadBatchSize = request.ActivityUploadBatchSize;
            existing.ShowTrayIcon = request.ShowTrayIcon;
            existing.ShowStartupNotification = request.ShowStartupNotification;

            await _context.SaveChangesAsync();

            return MapConfigToDto(existing);
        }

        private static MonitoringConfigDto MapConfigToDto(Domain.Entities.MonitoringConfig c) => new()
        {
            Id = c.Id,
            ComputerDeviceId = c.ComputerDeviceId,
            ScreenshotIntervalSeconds = c.ScreenshotIntervalSeconds,
            ScreenshotJpegQuality = c.ScreenshotJpegQuality,
            ActivityPollIntervalSeconds = c.ActivityPollIntervalSeconds,
            MinIntervalDurationSeconds = c.MinIntervalDurationSeconds,
            IdleThresholdSeconds = c.IdleThresholdSeconds,
            ActivityUploadIntervalSeconds = c.ActivityUploadIntervalSeconds,
            ActivityUploadBatchSize = c.ActivityUploadBatchSize,
            ShowTrayIcon = c.ShowTrayIcon,
            ShowStartupNotification = c.ShowStartupNotification
        };
    }
}
