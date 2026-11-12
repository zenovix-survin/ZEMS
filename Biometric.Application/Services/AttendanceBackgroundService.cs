using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Application.Services;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Infrastructure.Services;

public class AttendanceBackgroundService : BackgroundService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<AttendanceBackgroundService> _logger;

    public AttendanceBackgroundService(
        IServiceScopeFactory scopeFactory,
        ILogger<AttendanceBackgroundService> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ProcessCompletedShiftsAsync(stoppingToken);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Attendance background processing failed.");
            }

            await Task.Delay(TimeSpan.FromMinutes(5), stoppingToken);
        }
    }

    private async Task ProcessCompletedShiftsAsync(
        CancellationToken cancellationToken)
    {
        var timeZone = ShiftHelper.IstZone;
        var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(
            DateTime.UtcNow, timeZone);

        var today = DateOnly.FromDateTime(nowLocal);

        using var scope = _scopeFactory.CreateScope();

        var db = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        var processor = scope.ServiceProvider
            .GetRequiredService<IAttendanceProcessor>();

        var employees = await db.Employees
            .AsNoTracking()
            .Where(e => e.IsActive)
            .Select(e => new
            {
                e.Id,
                e.JoinDate,
                e.ShiftId,
                Shift = e.Shift
            })
            .ToListAsync(cancellationToken);

        foreach (var employee in employees)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var shift = employee.Shift;

            if (shift == null)
                continue;

            // Overnight shift attendance belongs to the previous date.
            var attendanceDate =
                ShiftHelper.IsOvernight(shift)
                    ? today.AddDays(-1)
                    : today;

            if (attendanceDate < employee.JoinDate)
                continue;

            var shiftEndLocal = ShiftHelper.GetShiftEndLocal(attendanceDate, shift);

            if (nowLocal < shiftEndLocal)
                continue;

            // Do not repeatedly process an already-generated date.
            var alreadyProcessed = await db.DailyAttendances
                .AnyAsync(a =>
                    a.EmployeeId == employee.Id &&
                    a.Date == attendanceDate,
                    cancellationToken);

            if (alreadyProcessed)
                continue;

            try
            {
                await processor.ProcessDayAsync(
                    employee.Id, attendanceDate);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Attendance processing failed for employee {EmployeeId}, date {Date}",
                    employee.Id,
                    attendanceDate);
            }
        }
    }
}
