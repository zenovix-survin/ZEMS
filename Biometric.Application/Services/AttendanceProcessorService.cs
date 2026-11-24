using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Application.Services;
using BiometricSystem.Biometric.Domain.Entities;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Infrastructure.Services;

public class AttendanceProcessorService : IAttendanceProcessor
{
    private readonly AppDbContext _dbContext;

    public AttendanceProcessorService(AppDbContext dbContext)
    {
        _dbContext = dbContext;
    }

    public async Task ProcessDayAsync(int employeeId, DateOnly date)//takes emp & that date 
    {
        // 1. Find that the employee exists and load shift
        var employee = await _dbContext.Employees
            .Include(e => e.Shift)
            .FirstOrDefaultAsync(e => e.Id == employeeId);

        if (employee == null)
        {
            throw new InvalidOperationException(
                $"Employee {employeeId} was not found.");
        }

        var shift = employee.Shift;
        var istZone = ShiftHelper.IstZone;

        // 2. Get punches for this date according to employee's shift window
        var (startIst, endIst) = ShiftHelper.GetShiftPunchWindowIst(date, shift);
        var windowStartUtc = ShiftHelper.ToUtc(startIst);
        var windowEndUtc = ShiftHelper.ToUtc(endIst);

        var punches = await _dbContext.PunchRecord
            .Where(p =>
                p.EmployeeId == employeeId &&
                p.PunchTime >= windowStartUtc &&
                p.PunchTime < windowEndUtc)
            .OrderBy(p => p.PunchTime)
            .ToListAsync();

        // 3. Find or create the daily attendance record.
        var attendance = await _dbContext.DailyAttendances
            .FirstOrDefaultAsync(a =>
                a.EmployeeId == employeeId &&
                a.Date == date)
            ?? new DailyAttendance
            {
                EmployeeId = employeeId,
                Date = date
            };

        //var wasAlreadyOnLeave =
        //    attendance?.Status == AttendanceStatus.OnLeave;

        var isNewRecord = attendance.Id == 0;

        // 4. Handle a day with no punches.
        if (punches.Count == 0)
        {
            if (shift == null)
            {
                throw new InvalidOperationException(
                    $"No shift is assigned to employee {employeeId}.");
            }

            // Determine whether this date is a weekly off.
            var dayName = date.DayOfWeek.ToString();
            var weeklyOffDays = (shift.WeeklyOffDays ?? "")
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (weeklyOffDays.Any(d => d.Equals(dayName, StringComparison.OrdinalIgnoreCase)))
            {
                await ReverseAutomaticAbsenceDeductionAsync(attendance);
                attendance.FirstIn = null;
                attendance.LastOut = null;
                attendance.WorkedMinutes = 0;
                attendance.BreakMinutes = 0;
                attendance.IsLate = false;
                attendance.LateMinutes = 0;
                attendance.IsEarlyExit = false;
                attendance.Status = AttendanceStatus.WeeklyOff;

                if (isNewRecord)
                {
                    _dbContext.DailyAttendances.Add(attendance);
                }

                await _dbContext.SaveChangesAsync();
                return;
            }

            // Determine whether this date is a holiday
            var isHoliday = await _dbContext.Holidays.AnyAsync(h => h.Date == date);
            if (isHoliday)
            {
                await ReverseAutomaticAbsenceDeductionAsync(attendance);
                attendance.FirstIn = null;
                attendance.LastOut = null;
                attendance.WorkedMinutes = 0;
                attendance.BreakMinutes = 0;
                attendance.IsLate = false;
                attendance.LateMinutes = 0;
                attendance.IsEarlyExit = false;
                attendance.Status = AttendanceStatus.Holyday;

                if (isNewRecord)
                {
                    _dbContext.DailyAttendances.Add(attendance);
                }

                await _dbContext.SaveChangesAsync();
                return;
            }

            // Calculate shift end in IST
            var shiftEndLocal = ShiftHelper.GetShiftEndLocal(date, shift);
            var nowLocal = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, istZone);

            // Shift has not ended yet. Do not mark leave yet.
            if (nowLocal < shiftEndLocal)
            {
                // If an existing record was created previously (e.g. from prior incorrect date assignment), remove it
                if (attendance.Id > 0)
                {
                    _dbContext.DailyAttendances.Remove(attendance);
                    await _dbContext.SaveChangesAsync();
                }
                return;
            }

            attendance.FirstIn = null;
            attendance.LastOut = null;
            attendance.WorkedMinutes = 0;
            attendance.BreakMinutes = 0;
            attendance.IsLate = false;
            attendance.LateMinutes = 0;
            attendance.IsEarlyExit = false;
            attendance.Status = AttendanceStatus.OnLeave;

            var hasApprovedLeave = await _dbContext.LeaveRequests.AnyAsync(l =>
                l.EmployeeId == employeeId &&
                l.Status == LeaveStatus.Approved &&
                l.FromDate <= date &&
                l.ToDate >= date);

            if (hasApprovedLeave)
            {
                // Approved leave was charged when it was approved, so it must never be
                // charged again as an unapproved absence.
                await ReverseAutomaticAbsenceDeductionAsync(attendance);
            }
            else
            {
                await ApplyAutomaticAbsenceDeductionAsync(attendance, date);
            }

            if (isNewRecord)
            {
                _dbContext.DailyAttendances.Add(attendance);
            }

            await _dbContext.SaveChangesAsync();
            return;
        }

        // 5. Find the first In and calculate punches.
        var firstIn = punches
            .Where(p => p.PunchType.Equals("In", StringComparison.OrdinalIgnoreCase))
            .Select(p => (DateTime?)p.PunchTime)
            .FirstOrDefault();

        // 6. Calculate worked minutes and breaks between OUT and next IN.
        decimal totalMinutes = 0;
        decimal breakMinutes = 0;
        DateTime? openIn = null;
        DateTime? previousOut = null;

        foreach (var punch in punches)
        {
            if (punch.PunchType.Equals("In", StringComparison.OrdinalIgnoreCase))
            {
                if (openIn == null)
                {
                    if (previousOut.HasValue && punch.PunchTime > previousOut.Value)
                    {
                        breakMinutes += (decimal)(punch.PunchTime - previousOut.Value).TotalMinutes;
                    }

                    openIn = punch.PunchTime;
                    previousOut = null;
                }
            }
            else if (punch.PunchType.Equals("Out", StringComparison.OrdinalIgnoreCase) && openIn.HasValue)
            {
                if (punch.PunchTime > openIn.Value)
                {
                    totalMinutes += (decimal)(punch.PunchTime - openIn.Value).TotalMinutes;
                }

                openIn = null;
                previousOut = punch.PunchTime;
            }
        }

        // If employee is currently punched in, lastOut is null until they punch out
        DateTime? lastOut = openIn.HasValue ? null : punches
            .Where(p => p.PunchType.Equals("Out", StringComparison.OrdinalIgnoreCase))
            .Select(p => (DateTime?)p.PunchTime)
            .LastOrDefault();

        // 7. Late and Early exit calculation
        var isLate = false;
        int lateMinutes = 0;
        var isEarlyExit = false;

        var shiftStartLocal = shift != null ? date.ToDateTime(shift.StartTime) : date.ToDateTime(new TimeOnly(9, 0));
        var shiftEndLocalNow = ShiftHelper.GetShiftEndLocal(date, shift);

        if (firstIn.HasValue && shift != null)
        {
            var firstInUtc = DateTime.SpecifyKind(firstIn.Value, DateTimeKind.Utc);
            var firstInLocal = TimeZoneInfo.ConvertTimeFromUtc(firstInUtc, istZone);
            var graceEndLocal = shiftStartLocal.AddMinutes(shift.GraceMinutes);

            if (firstInLocal > graceEndLocal)
            {
                isLate = true;
                lateMinutes = (int)Math.Floor((firstInLocal - graceEndLocal).TotalMinutes);
            }
        }

        if (lastOut.HasValue && !openIn.HasValue && shift != null)
        {
            var lastOutUtc = DateTime.SpecifyKind(lastOut.Value, DateTimeKind.Utc);
            var lastOutLocal = TimeZoneInfo.ConvertTimeFromUtc(lastOutUtc, istZone);

            if (lastOutLocal < shiftEndLocalNow)
            {
                isEarlyExit = true;
            }
        }

        // 8. Determine attendance status
        int workedMinutes = (int)Math.Round(totalMinutes);
        AttendanceStatus status;

        if (!firstIn.HasValue && lastOut.HasValue)
        {
            status = AttendanceStatus.MissingPunch;
        }
        else if (!firstIn.HasValue)
        {
            status = AttendanceStatus.MissingPunch;
        }
        else if (workedMinutes >= (shift?.FullDayMinHours ?? 8) * 60)
        {
            status = AttendanceStatus.Present;
        }
        else if (openIn.HasValue)
        {
            var nowLocalForStatus = TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, istZone);
            if (nowLocalForStatus > shiftEndLocalNow)
            {
                // Shift has ended but employee never punched out
                status = AttendanceStatus.MissingPunch;
            }
            else
            {
                // Employee is currently working
                status = AttendanceStatus.Present;
            }
        }
        else if (workedMinutes >= (shift?.HalfDayMinHours ?? 4) * 60)
        {
            status = AttendanceStatus.HalfDay;
        }
        else
        {
            status = AttendanceStatus.MissingPunch;
        }

        // 9. Save calculated result
        await ReverseAutomaticAbsenceDeductionAsync(attendance);
        attendance.FirstIn = firstIn;
        attendance.LastOut = lastOut;
        attendance.WorkedMinutes = workedMinutes;
        attendance.BreakMinutes = (int)Math.Round(breakMinutes);
        attendance.IsLate = isLate;
        attendance.LateMinutes = lateMinutes;
        attendance.IsEarlyExit = isEarlyExit;
        attendance.Status = status;

        if (isNewRecord)
        {
            _dbContext.DailyAttendances.Add(attendance);
        }

        await _dbContext.SaveChangesAsync();
    }

    //private async Task ApplyAutomaticAbsenceDeductionAsync(
    //    DailyAttendance attendance, DateOnly date)
    //{
    //    // Processing may run repeatedly; a recorded automatic deduction is final for
    //    // this attendance date unless punches or approved leave later change it.
    //    if (attendance.DeductedDays.HasValue)
    //        return;

    //    var monthStart = new DateOnly(date.Year, date.Month, 1);
    //    var monthEnd = monthStart.AddMonths(1).AddDays(-1);

    //    // One unapproved absence day per calendar month is charged to Paid Leave.
    //    // Every later unapproved absence (including consecutive days) is LWP.
    //    var paidAbsenceAlreadyUsed = await _dbContext.DailyAttendances.AnyAsync(a =>
    //        a.EmployeeId == attendance.EmployeeId &&
    //        a.Date >= monthStart &&
    //        a.Date <= monthEnd &&
    //        a.Id != attendance.Id &&
    //        a.DeductedLeaveType == "Paid Leave" &&
    //        a.DeductedDays > 0);

    //    if (paidAbsenceAlreadyUsed)
    //    {
    //        attendance.DeductedLeaveType = "LWP";
    //        attendance.DeductedDays = 1m;
    //        return;
    //    }

    //    var balance = await _dbContext.LeaveBalances.FirstOrDefaultAsync(b =>
    //        b.EmployeeId == attendance.EmployeeId &&
    //        b.Year == date.Year &&
    //        b.LeaveType == "Paid Leave");

    //    if (balance == null || balance.TotalAllowed - balance.Used < 1m)
    //    {
    //        attendance.DeductedLeaveType = "LWP";
    //        attendance.DeductedDays = 1m;
    //        return;
    //    }

    //    balance.Used += 1m;
    //    attendance.DeductedLeaveType = "Paid Leave";
    //    attendance.DeductedDays = 1m;
    //}


    private async Task ApplyAutomaticAbsenceDeductionAsync(
    DailyAttendance attendance,
    DateOnly date)
    {
        // Remove the previous automatic deduction before recalculating.
        // This also allows previously marked LWP records to be corrected.
        if (attendance.DeductedDays.HasValue)
        {
            await ReverseAutomaticAbsenceDeductionAsync(attendance);
        }

        var monthStart = new DateOnly(date.Year, date.Month, 1);

        // Only an earlier absence in this month can consume
        // the one automatic Paid Leave adjustment.
        var paidAbsenceAlreadyUsed = await _dbContext.DailyAttendances
            .AnyAsync(a =>
                a.EmployeeId == attendance.EmployeeId &&
                a.Date >= monthStart &&
                a.Date < date &&
                a.DeductedLeaveType == "Paid Leave" &&
                a.DeductedDays > 0);

        if (paidAbsenceAlreadyUsed)
        {
            attendance.DeductedLeaveType = "LWP";
            attendance.DeductedDays = 1m;
            return;
        }

        var balance = await _dbContext.LeaveBalances
            .FirstOrDefaultAsync(b =>
                b.EmployeeId == attendance.EmployeeId &&
                b.Year == date.Year &&
                b.LeaveType == "Paid Leave");

        if (balance == null ||
            balance.TotalAllowed - balance.Used < 1m)
        {
            attendance.DeductedLeaveType = "LWP";
            attendance.DeductedDays = 1m;
            return;
        }

        balance.Used += 1m;

        attendance.DeductedLeaveType = "Paid Leave";
        attendance.DeductedDays = 1m;
    }

    private async Task ReverseAutomaticAbsenceDeductionAsync(DailyAttendance attendance)
    {
        if (attendance.DeductedLeaveType == "Paid Leave" && attendance.DeductedDays > 0)
        {
            var balance = await _dbContext.LeaveBalances.FirstOrDefaultAsync(b =>
                b.EmployeeId == attendance.EmployeeId &&
                b.Year == attendance.Date.Year &&
                b.LeaveType == "Paid Leave");

            if (balance != null)
                balance.Used = Math.Max(0m, balance.Used - attendance.DeductedDays.Value);
        }

        attendance.DeductedLeaveType = null;
        attendance.DeductedDays = null;
    }

    public async Task ProcessDateRangeAsync(int employeeId, DateOnly from, DateOnly to)
    {
        var employee = await _dbContext.Employees
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == employeeId);

        if (employee == null)
            throw new InvalidOperationException(
                $"Employee {employeeId} was not found.");

        // Never process dates before the employee joined.
        var startDate = from < employee.JoinDate
            ? employee.JoinDate
            : from;

        var istZone = ShiftHelper.IstZone;
        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, istZone));

        var endDate = to > today ? today : to;

        if (startDate > endDate)
            return;

        for (var date = startDate; date <= endDate; date = date.AddDays(1))
        {
            await ProcessDayAsync(employeeId, date);
        }
    }

    public async Task ProcessAllActiveEmployeesAsync(DateOnly? targetDate = null)
    {
        var istZone = ShiftHelper.IstZone;
        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, istZone));

        var dateToProcess = targetDate ?? today;

        var activeEmployees = await _dbContext.Employees
            .AsNoTracking()
            .Where(e => e.IsActive && e.JoinDate <= dateToProcess)
            .Select(e => e.Id)
            .ToListAsync();

        foreach (var empId in activeEmployees)
        {
            try
            {
                await ProcessDayAsync(empId, dateToProcess);
            }
            catch
            {
                // Continue processing other employees if one encounters an issue
            }
        }
    }

    public async Task<(List<AttendanceResponseDto> Items, int TotalCount)> GetAsync(
        DateOnly from,
        DateOnly to,
        int? employeeId,
        string? department,
        AttendanceStatus? status,
        int page,
        int pageSize)
    {
        // Generate attendance for all active employees for each requested date.
        var istZone = ShiftHelper.IstZone;
        var today = DateOnly.FromDateTime(
            TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, istZone));

        var endDate = to > today ? today : to;

        for (var date = from; date <= endDate; date = date.AddDays(1))
        {
            await ProcessAllActiveEmployeesAsync(date);
        }

        // Clean up any empty in-progress ghost records (no punches recorded and not on leave/holiday/weekly off)
        var ghostRecords = await _dbContext.DailyAttendances
            .Where(a => a.Date >= from && a.Date <= to && !a.FirstIn.HasValue && !a.LastOut.HasValue && a.WorkedMinutes == 0 && (a.Status == AttendanceStatus.Present || a.Status == AttendanceStatus.HalfDay))
            .ToListAsync();

        if (ghostRecords.Count > 0)
        {
            var ghostEmployeeDates = ghostRecords
                .Select(a => new { a.EmployeeId, a.Date })
                .ToList();

            _dbContext.DailyAttendances.RemoveRange(ghostRecords);
            await _dbContext.SaveChangesAsync();

            foreach (var item in ghostEmployeeDates)
            {
                await ProcessDayAsync(item.EmployeeId, item.Date);
            }
        }

        var query =
            from attendance in _dbContext.DailyAttendances.AsNoTracking()
            join employee in _dbContext.Employees.AsNoTracking()
                on attendance.EmployeeId equals employee.Id
            select new { attendance, employee };

        query = query.Where(x =>
            x.attendance.Date >= from &&
            x.attendance.Date <= to);

        if (employeeId.HasValue)
        {
            query = query.Where(x =>
                x.attendance.EmployeeId == employeeId.Value);
        }

        if (!string.IsNullOrWhiteSpace(department))
        {
            query = query.Where(x =>
                x.employee.Department == department);
        }

        if (status.HasValue)
        {
            query = query.Where(x =>
                x.attendance.Status == status.Value);
        }

        var totalCount = await query.CountAsync();

        var items = await query
            .OrderByDescending(x => x.attendance.Date)
            .ThenBy(x => x.employee.EmployeeCode)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(x => new AttendanceResponseDto
            {
                Id = x.attendance.Id,
                EmployeeId = x.attendance.EmployeeId,
                EmployeeCode = x.employee.EmployeeCode,
                EmployeeName = x.employee.FullName,
                Department = x.employee.Department,
                Date = x.attendance.Date,
                FirstIn = x.attendance.FirstIn,
                LastOut = x.attendance.LastOut,
                WorkedMinutes = x.attendance.WorkedMinutes,
                BreakMinutes = x.attendance.BreakMinutes,
                Status = x.attendance.Status,
                IsLate = x.attendance.IsLate,
                LateMinutes = x.attendance.LateMinutes,
                IsEarlyExit = x.attendance.IsEarlyExit,
                Remarks = x.attendance.Remarks,
                DeductedLeaveType = x.attendance.DeductedLeaveType,
                DeductedDays = x.attendance.DeductedDays
            })
            .ToListAsync();

        return (items, totalCount);
    }
}
