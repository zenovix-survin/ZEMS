using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using static BiometricSystem.Biometric.Application.DTOs.MonitoringDto;

namespace BiometricSystem.Biometric.Application.Services;

public sealed class ProductivityAnalyticsService
{
    private readonly AppDbContext _context;
    private readonly TimeZoneInfo _timeZone;

    public const int MaxReportDays = 90;

    public ProductivityAnalyticsService(AppDbContext context,IConfiguration configuration)
    {
        _context = context;

        var timeZoneId =
            configuration["MonitoringReporting:TimeZoneId"]
            ?? "India Standard Time";

        _timeZone = TimeZoneInfo.FindSystemTimeZoneById(timeZoneId);
    }

    // Represents the reporting window of one scheduled shift.
    private sealed record ReportWindow(
        DateTime Date,
        DateTime StartUtc,
        DateTime EndUtc,
        bool HasShift);

    // An existing activity interval clipped to the report window.
    private sealed record ActivityInterval(
        DateTime Start,
        DateTime End,
        bool IsIdle,
        string Category,
        string? Application,
        string? Domain);

    private sealed record Boundary(
        DateTime Time,
        int Index,
        bool IsStart);

    // ----------------------------------------------------------
    // DAILY SHIFT PERFORMANCE
    // ----------------------------------------------------------

    public async Task<EmployeePerformanceSummaryDto>
        GetEmployeeShiftPerformanceAsync(
            int employeeId,
            DateTime date)
    {
        var employee = await _context.Employees
            .AsNoTracking()
            .Include(e => e.Shift)
            .FirstOrDefaultAsync(e => e.Id == employeeId);

        if (employee == null)
        {
            return new EmployeePerformanceSummaryDto
            {
                EmployeeId = employeeId,
                Date = date.Date,
                ShiftStatus = "Unavailable",
                TotalShiftSeconds = 0
            };
        }

        var window = ResolveWindow(employee.Shift, date);

        var nowUtc = DateTime.UtcNow;

        var logs = await LoadActivitiesAsync(
            employeeId,
            window.StartUtc,
            window.EndUtc,
            nowUtc);

        return BuildSummary(
            employeeId,
            window,
            logs,
            nowUtc);
    }

    // ----------------------------------------------------------
    // DATE-RANGE DASHBOARD
    // ----------------------------------------------------------

    public async Task<EmployeeMonitoringDashboardDto>
        GetEmployeeDashboardAsync(
            int employeeId,
            DateTime from,
            DateTime to)
    {
        from = from.Date;
        to = to.Date;

        if (to < from ||
            (to - from).TotalDays >= MaxReportDays)
        {
            throw new ArgumentException(
                $"Report must cover between 1 and " +
                $"{MaxReportDays} days.");
        }

        var employee = await _context.Employees
            .AsNoTracking()
            .Include(e => e.Shift)
            .FirstOrDefaultAsync(e => e.Id == employeeId);

        if (employee == null)
        {
            return new EmployeeMonitoringDashboardDto
            {
                EmployeeId = employeeId
            };
        }

        var windows = new List<ReportWindow>();

        for (var day = from; day <= to; day = day.AddDays(1))
        {
            windows.Add(ResolveWindow(employee.Shift, day));
        }

        var nowUtc = DateTime.UtcNow;

        // Load the entire requested period in one database query.
        var logs = await LoadActivitiesAsync(
            employeeId,
            windows.Min(w => w.StartUtc),
            windows.Max(w => w.EndUtc),
            nowUtc);

        var dailyPerformance = windows
            .Select(window => BuildSummary(
                employeeId,
                window,
                logs,
                nowUtc))
            .ToList();

        return new EmployeeMonitoringDashboardDto
        {
            EmployeeId = employeeId,

            EmployeeName = employee.FullName
                ?? string.Empty,

            EmployeeCode = employee.EmployeeCode
                ?? string.Empty,

            Department = employee.Department
                ?? string.Empty,

            ShiftName = employee.Shift?.Name
                ?? "No Shift",

            FromDate = from,
            ToDate = to,

            DailyPerformance = dailyPerformance
        };
    }

    // ----------------------------------------------------------
    // REPORTING TIME WINDOW
    // ----------------------------------------------------------

    private ReportWindow ResolveWindow(
        Shift? shift,
        DateTime date)
    {
        var localDate = DateTime.SpecifyKind(
            date.Date,
            DateTimeKind.Unspecified);

        DateTime localStart;
        DateTime localEnd;

        if (shift == null)
        {
            // No assigned shift: report the local calendar day.
            // Do not invent contractual working hours.
            localStart = localDate;
            localEnd = localDate.AddDays(1);
        }
        else
        {
            localStart = localDate.Add(
                shift.StartTime.ToTimeSpan());

            localEnd = localDate.Add(
                shift.EndTime.ToTimeSpan());

            // Example: 10 PM to 6 AM on the following day.
            if (localEnd <= localStart)
            {
                localEnd = localEnd.AddDays(1);
            }
        }

        return new ReportWindow(
            localDate,
            TimeZoneInfo.ConvertTimeToUtc(
                localStart, _timeZone),
            TimeZoneInfo.ConvertTimeToUtc(
                localEnd, _timeZone),
            shift != null);
    }

    // ----------------------------------------------------------
    // LOAD EXISTING ACTIVITY RECORDS
    // ----------------------------------------------------------

    private async Task<List<EmployeeActivityLog>>
        LoadActivitiesAsync(
            int employeeId,
            DateTime startUtc,
            DateTime endUtc,
            DateTime nowUtc)
    {
        if (endUtc > nowUtc)
        {
            endUtc = nowUtc;
        }

        if (endUtc <= startUtc)
        {
            return new List<EmployeeActivityLog>();
        }

        // Include any completed interval overlapping the period.
        // This also includes records that began before the shift.
        return await _context.EmployeeActivityLogs
            .AsNoTracking()
            .Where(x =>
                x.EmployeeId == employeeId &&
                x.EndedAtUtc.HasValue &&
                x.StartedAtUtc < endUtc &&
                x.EndedAtUtc.Value > startUtc &&
                x.EndedAtUtc.Value > x.StartedAtUtc)
            .ToListAsync();
    }

    // ----------------------------------------------------------
    // CREATE DAILY SUMMARY
    // ----------------------------------------------------------

    private EmployeePerformanceSummaryDto BuildSummary(
        int employeeId,
        ReportWindow window,
        IReadOnlyList<EmployeeActivityLog> logs,
        DateTime nowUtc)
    {
        var reportEnd = window.EndUtc < nowUtc
            ? window.EndUtc
            : nowUtc;

        var shiftStatus = !window.HasShift
            ? "NoShift"
            : nowUtc < window.StartUtc
                ? "NotStarted"
                : nowUtc >= window.EndUtc
                    ? "Completed"
                    : "InProgress";

        int totalShiftSeconds = window.HasShift
            ? ToSeconds(
                (window.EndUtc - window.StartUtc).TotalSeconds)
            : 0;

        var result = new EmployeePerformanceSummaryDto
        {
            EmployeeId = employeeId,
            Date = window.Date,
            ShiftStatus = shiftStatus,
            TotalShiftSeconds = totalShiftSeconds
        };

        // Future shifts have no observed activity.
        if (reportEnd <= window.StartUtc)
        {
            return result;
        }

        var intervals = new List<ActivityInterval>();

        foreach (var log in logs)
        {
            if (!log.EndedAtUtc.HasValue)
                continue;

            if (log.StartedAtUtc >= reportEnd ||
                log.EndedAtUtc.Value <= window.StartUtc)
                continue;

            var start = log.StartedAtUtc > window.StartUtc
                ? log.StartedAtUtc
                : window.StartUtc;

            var end = log.EndedAtUtc.Value < reportEnd
                ? log.EndedAtUtc.Value
                : reportEnd;

            if (end <= start)
                continue;

            bool isIdle = string.Equals(
                log.ActivityType,
                "Idle",
                StringComparison.OrdinalIgnoreCase);

            intervals.Add(new ActivityInterval(
                start,
                end,
                isIdle,
                NormalizeCategory(log.ProductivityCategory),
                NormalizeApplication(log.ApplicationName),
                GetDomain(log.WebsiteUrl)));
        }

        // ------------------------------------------------------
        // RECONCILE OVERLAPPING INTERVALS
        // ------------------------------------------------------

        var boundaries = intervals
            .SelectMany((interval, index) => new[]
            {
                new Boundary(interval.Start, index, true),
                new Boundary(interval.End, index, false)
            })
            .OrderBy(x => x.Time)
            .ToList();

        var active = new HashSet<int>();

        var categories = new Dictionary<string, double>(
            StringComparer.OrdinalIgnoreCase)
        {
            ["Productive"] = 0,
            ["Unproductive"] = 0,
            ["Neutral"] = 0,
            ["Unclassified"] = 0
        };

        var applications = new Dictionary<string, double>(
            StringComparer.OrdinalIgnoreCase);

        var websites = new Dictionary<string, double>(
            StringComparer.OrdinalIgnoreCase);

        double idleSeconds = 0;

        DateTime? previous = null;

        foreach (var group in boundaries.GroupBy(x => x.Time))
        {
            if (previous.HasValue &&
                group.Key > previous.Value &&
                active.Count > 0)
            {
                var seconds =
                    (group.Key - previous.Value).TotalSeconds;

                var current = active
                    .Select(index => intervals[index])
                    .ToList();

                // Entire segment is idle.
                if (current.All(x => x.IsIdle))
                {
                    idleSeconds += seconds;
                }

                // Entire segment is non-idle.
                else if (current.All(x => !x.IsIdle))
                {
                    var distinctCategories = current
                        .Select(x => x.Category)
                        .Distinct(
                            StringComparer.OrdinalIgnoreCase)
                        .ToList();

                    // Conflicting classifications must not be
                    // assigned arbitrarily to one category.
                    var category = distinctCategories.Count == 1
                        ? distinctCategories[0]
                        : "Unclassified";

                    categories[category] += seconds;

                    AddConsistentUsage(
                        applications,
                        current.Select(x => x.Application),
                        seconds);

                    AddConsistentUsage(
                        websites,
                        current.Select(x => x.Domain),
                        seconds);
                }

                // Conflicting idle and active records are left
                // unobserved instead of counting both.
            }

            foreach (var boundary in group)
            {
                if (boundary.IsStart)
                    active.Add(boundary.Index);
                else
                    active.Remove(boundary.Index);
            }

            previous = group.Key;
        }

        // ------------------------------------------------------
        // CALCULATE METRICS
        // ------------------------------------------------------

        result.ProductiveSeconds =
            ToSeconds(categories["Productive"]);

        result.UnproductiveSeconds =
            ToSeconds(categories["Unproductive"]);

        result.NeutralSeconds =
            ToSeconds(categories["Neutral"]);

        result.UnclassifiedSeconds =
            ToSeconds(categories["Unclassified"]);

        result.IdleSeconds =
            ToSeconds(idleSeconds);

        result.ActiveSeconds =
            result.ProductiveSeconds +
            result.UnproductiveSeconds +
            result.NeutralSeconds +
            result.UnclassifiedSeconds;

        result.TotalTrackedSeconds =
            result.ActiveSeconds +
            result.IdleSeconds;

        int elapsedSeconds = ToSeconds(
            (reportEnd - window.StartUtc).TotalSeconds);

        result.UnobservedSeconds = Math.Max(
            0,
            elapsedSeconds - result.TotalTrackedSeconds);

        int classifiedSeconds =
            result.ProductiveSeconds +
            result.UnproductiveSeconds +
            result.NeutralSeconds;

        result.ClassificationCoveragePercentage =
            result.ActiveSeconds > 0
                ? Math.Round(
                    (double)classifiedSeconds /
                    result.ActiveSeconds * 100, 2)
                : 0;

        result.ProductiveActivePercentage =
            result.ActiveSeconds > 0 &&
            classifiedSeconds > 0
                ? Math.Round(
                    (double)result.ProductiveSeconds /
                    result.ActiveSeconds * 100, 2)
                : null;

        // Productive share of the scheduled shift.
        result.ProductivityScorePercentage =
            totalShiftSeconds > 0
                ? Math.Round(
                    (double)result.ProductiveSeconds /
                    totalShiftSeconds * 100, 2)
                : 0;

        // Application and domain views are different breakdowns.
        // Their combined duration must NOT be treated as active time.
        result.TopApplicationsAndWebsites = applications
            .Select(x => new TopUsageItemDto
            {
                Name = x.Key,
                Type = "Application",
                DurationSeconds = ToSeconds(x.Value)
            })
            .Concat(
                websites.Select(x => new TopUsageItemDto
                {
                    Name = x.Key,
                    Type = "Website",
                    DurationSeconds = ToSeconds(x.Value)
                }))
            .OrderByDescending(x => x.DurationSeconds)
            .ThenBy(x => x.Name)
            .Take(10)
            .ToList();

        return result;
    }

    // ----------------------------------------------------------
    // HELPERS
    // ----------------------------------------------------------

    private static void AddConsistentUsage(
        Dictionary<string, double> destination,
        IEnumerable<string?> values,
        double seconds)
    {
        var names = values
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x!)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Do not guess which application or domain was active
        // if overlapping records disagree.
        if (names.Count != 1)
            return;

        var name = names[0];

        destination[name] =
            destination.GetValueOrDefault(name) + seconds;
    }

    private static string NormalizeCategory(string? value)
    {
        return value?.Trim().ToLowerInvariant() switch
        {
            "productive" => "Productive",
            "unproductive" => "Unproductive",
            "neutral" => "Neutral",
            _ => "Unclassified"
        };
    }

    private static string? NormalizeApplication(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        return Path.GetFileNameWithoutExtension(value.Trim());
    }

    private static string? GetDomain(string? websiteUrl)
    {
        if (string.IsNullOrWhiteSpace(websiteUrl))
            return null;

        if (!Uri.TryCreate(
                websiteUrl,
                UriKind.Absolute,
                out var uri))
            return null;

        if (uri.Scheme != Uri.UriSchemeHttp &&
            uri.Scheme != Uri.UriSchemeHttps)
            return null;

        // Return only the hostname, not paths, queries,
        // credentials or URL fragments.
        return uri.IdnHost
            .TrimEnd('.')
            .ToLowerInvariant();
    }

    private static int ToSeconds(double value)
    {
        return (int)Math.Floor(Math.Max(0, value));
    }
}