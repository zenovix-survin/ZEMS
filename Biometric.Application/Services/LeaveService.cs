using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Application.Services;

public class LeaveService : ILeaveService
{
    private readonly AppDbContext _context;

    public LeaveService(AppDbContext context)
    {
        _context = context;
    }

    public async Task<LeaveResponseDto> ApplyLeaveAsync(
        int employeeId, ApplyLeaveDto dto)
    {
        if (dto.FromDate > dto.ToDate)
            throw new ArgumentException("FromDate cannot be after ToDate.");

        if (dto.IsHalfDay && dto.FromDate != dto.ToDate)
            throw new ArgumentException("Half-day leave must be for one date.");

        var employee = await _context.Employees
            .FirstOrDefaultAsync(e => e.Id == employeeId && e.IsActive);

        if (employee == null)
            throw new KeyNotFoundException("Active employee not found.");

        if (string.IsNullOrWhiteSpace(dto.LeaveType))
            throw new ArgumentException("Leave type is required.");

        if (string.IsNullOrWhiteSpace(dto.Reason))
            throw new ArgumentException("Leave reason is required.");

        var overlapping = await _context.LeaveRequests.AnyAsync(l =>
            l.EmployeeId == employeeId &&
            (l.Status == LeaveStatus.Pending ||
             l.Status == LeaveStatus.Approved) &&
            l.FromDate <= dto.ToDate &&
            l.ToDate >= dto.FromDate);

        if (overlapping)
            throw new InvalidOperationException(
                "A pending or approved leave already overlaps these dates.");

        var days = await CalculateLeaveDaysAsync(
            dto.FromDate, dto.ToDate, dto.IsHalfDay);

        if (days <= 0)
            throw new ArgumentException(
                "The selected date range contains no eligible leave days.");

        // Check available leave balance (Casual Leave / Paid Leave)
        var year = dto.FromDate.Year;
        var requestedType = dto.LeaveType.Trim();
        // Automatically create missing monthly Paid Leave credits
        // before checking the requested leave balance.
        var now = DateTime.UtcNow;

        if (year == now.Year)
        {
            await CreditMonthlyLeaveAsync(year, now.Month);
        }

        var balance = await _context.LeaveBalances.FirstOrDefaultAsync(b =>
    b.EmployeeId == employeeId &&
    b.Year == year &&
    b.LeaveType.ToLower() == requestedType.ToLower());

        var availableBalance = balance != null ? (balance.TotalAllowed - balance.Used) : 0m;
        if (availableBalance <= 0m)
        {
            throw new InvalidOperationException("Your leave balance is 0. You cannot apply for leave.");
        }

        if (availableBalance < days)
        {
            throw new InvalidOperationException($"Insufficient leave balance. Available: {availableBalance} day(s), Requested: {days} day(s).");
        }

        var leave = new LeaveRequest
        {
            EmployeeId = employeeId,
            LeaveType = requestedType,
            FromDate = dto.FromDate,
            ToDate = dto.ToDate,
            IsHalfDay = dto.IsHalfDay,
            Reason = dto.Reason.Trim(),
            AppliedAtUtc = DateTime.UtcNow,
            Status = LeaveStatus.Pending
        };

        _context.LeaveRequests.Add(leave);
        await _context.SaveChangesAsync();

        return await MapLeaveAsync(leave.Id);
    }

    public async Task<List<LeaveResponseDto>> GetMyLeaveAsync(int employeeId)
    {
        var ids = await _context.LeaveRequests
            .Where(l => l.EmployeeId == employeeId)
            .OrderByDescending(l => l.AppliedAtUtc)
            .Select(l => l.Id)
            .ToListAsync();

        var result = new List<LeaveResponseDto>();

        foreach (var id in ids)
            result.Add(await MapLeaveAsync(id));

        return result;
    }

    public async Task<List<LeaveBalanceResDto>> GetMyLeaveBalanceAsync(
        int employeeId, int? year = null)
    {
        var now = DateTime.UtcNow;
        var selectedYear = year ?? now.Year;

        // Automatically catch up missing monthly credits for the current year.
        if (selectedYear == now.Year)
        {
            await CreditMonthlyLeaveAsync(selectedYear, now.Month);
        }

        //var selectedYear = year ?? DateTime.UtcNow.Year;

        return await _context.LeaveBalances
            .Where(b => b.EmployeeId == employeeId && b.Year == selectedYear)
            .OrderBy(b => b.LeaveType)
            .Select(b => new LeaveBalanceResDto
            {
                LeaveType = b.LeaveType,
                TotalAllowed = b.TotalAllowed,
                Used = b.Used,
                Available = b.TotalAllowed - b.Used
            })
            .ToListAsync();
    }

    public async Task<bool> CancelLeaveAsync(int leaveId, int employeeId)
    {
        var leave = await _context.LeaveRequests
            .FirstOrDefaultAsync(l =>
                l.Id == leaveId && l.EmployeeId == employeeId);

        if (leave == null)
            return false;

        if (leave.Status != LeaveStatus.Pending)
            throw new InvalidOperationException(
                "Only pending leave requests can be cancelled.");

        leave.Status = LeaveStatus.Cancelled;
        await _context.SaveChangesAsync();

        return true;
    }

    public async Task<List<LeaveResponseDto>> GetAllRequestsAsync(
        LeaveStatus? status = null, int? employeeId = null)
    {
        var query = _context.LeaveRequests.AsQueryable();

        if (status.HasValue)
            query = query.Where(l => l.Status == status.Value);

        if (employeeId.HasValue)
            query = query.Where(l => l.EmployeeId == employeeId.Value);

        var ids = await query
            .OrderByDescending(l => l.AppliedAtUtc)
            .Select(l => l.Id)
            .ToListAsync();

        var result = new List<LeaveResponseDto>();

        foreach (var id in ids)
            result.Add(await MapLeaveAsync(id));

        return result;
    }

    public async Task<bool> ApproveLeaveAsync(
        int leaveId, int? reviewerEmployeeId = null, string? remark = null)
    {
        await using var transaction =
            await _context.Database.BeginTransactionAsync();

        var leave = await _context.LeaveRequests
            .FirstOrDefaultAsync(l => l.Id == leaveId);

        if (leave == null)
            return false;

        if (leave.Status != LeaveStatus.Pending)
            throw new InvalidOperationException(
                "Only pending leave requests can be approved.");

        if (reviewerEmployeeId.HasValue && reviewerEmployeeId.Value > 0)
        {
            var reviewerExists = await _context.Employees.AnyAsync(
                e => e.Id == reviewerEmployeeId.Value && e.IsActive);

            if (reviewerExists)
            {
                leave.ReviewedByEmployeeId = reviewerEmployeeId.Value;
            }
        }

        var days = await CalculateLeaveDaysAsync(
            leave.FromDate, leave.ToDate, leave.IsHalfDay);

        // Deduct from the balance for the year the leave starts in.
        var year = leave.FromDate.Year;
        var requestedType = leave.LeaveType;

        var balance = await _context.LeaveBalances.FirstOrDefaultAsync(b =>
           b.EmployeeId == leave.EmployeeId &&
           b.Year == year &&
           b.LeaveType == requestedType);

        // An absence may have been processed before the request was approved.
        // Replace that automatic charge with the approved-leave charge, rather than
        // charging the same date twice.
        var automaticAbsences = await _context.DailyAttendances
            .Where(a => a.EmployeeId == leave.EmployeeId &&
                        a.Date >= leave.FromDate &&
                        a.Date <= leave.ToDate &&
                        a.DeductedDays.HasValue)
            .ToListAsync();

        var paidAbsenceDays = automaticAbsences
            .Where(a => a.DeductedLeaveType == "Paid Leave")
            .Sum(a => a.DeductedDays!.Value);

        if (balance == null || balance.TotalAllowed - balance.Used + paidAbsenceDays < days)
            throw new InvalidOperationException(
                "Insufficient leave balance.");

        balance.Used = balance.Used - paidAbsenceDays + days;
        foreach (var attendance in automaticAbsences)
        {
            attendance.DeductedLeaveType = null;
            attendance.DeductedDays = null;
        }

        leave.Status = LeaveStatus.Approved;
        if (!string.IsNullOrWhiteSpace(remark))
        {
            leave.Remark = remark.Trim();
        }

        await _context.SaveChangesAsync();
        await transaction.CommitAsync();

        return true;
    }

    public async Task<bool> RejectLeaveAsync(
        int leaveId, int? reviewerEmployeeId = null, string? reason = null)
    {
        var leave = await _context.LeaveRequests
            .FirstOrDefaultAsync(l => l.Id == leaveId);

        if (leave == null)
            return false;

        if (leave.Status != LeaveStatus.Pending)
            throw new InvalidOperationException(
                "Only pending leave requests can be rejected.");

        if (reviewerEmployeeId.HasValue && reviewerEmployeeId.Value > 0)
        {
            var reviewerExists = await _context.Employees.AnyAsync(
                e => e.Id == reviewerEmployeeId.Value && e.IsActive);

            if (reviewerExists)
            {
                leave.ReviewedByEmployeeId = reviewerEmployeeId.Value;
            }
        }

        leave.Status = LeaveStatus.Rejected;
        if (!string.IsNullOrWhiteSpace(reason))
        {
            leave.Remark = reason.Trim();
        }

        await _context.SaveChangesAsync();

        return true;
    }

    public async Task CreditMonthlyLeaveAsync(int year, int month)
    {
        if (month < 1 || month > 12)
            throw new ArgumentOutOfRangeException(nameof(month));

        var targetMonthEnd = new DateOnly(year, month, 1)
            .AddMonths(1)
            .AddDays(-1);

        var employees = await _context.Employees
            .Where(e => e.IsActive && e.JoinDate <= targetMonthEnd)
            .ToListAsync();

        foreach (var employee in employees)
        {
            // Start from January of the requested year,
            // or the employee's joining month if they joined during this year.
            var startMonth = employee.JoinDate.Year == year
                ? employee.JoinDate.Month
                : 1;

            if (employee.JoinDate.Year > year)
                continue;

            for (int currentMonth = startMonth;
                 currentMonth <= month;
                 currentMonth++)
            {
                var alreadyCredited = await _context.leaveAccruals
                    .AnyAsync(a =>
                        a.EmployeeId == employee.Id &&
                        a.Year == year &&
                        a.Month == currentMonth &&
                        a.LeaveType == "Paid Leave");

                if (alreadyCredited)
                    continue;

                var balance = await _context.LeaveBalances
                    .FirstOrDefaultAsync(b =>
                        b.EmployeeId == employee.Id &&
                        b.Year == year &&
                        b.LeaveType == "Paid Leave");

                if (balance == null)
                {
                    balance = new LeaveBalance
                    {
                        EmployeeId = employee.Id,
                        Year = year,
                        LeaveType = "Paid Leave",
                        TotalAllowed = 0m,
                        Used = 0m
                    };

                    _context.LeaveBalances.Add(balance);
                }

                balance.TotalAllowed += 1.5m;

                _context.leaveAccruals.Add(new LeaveAccrual
                {
                    EmployeeId = employee.Id,
                    Year = year,
                    Month = currentMonth,
                    LeaveType = "Paid Leave",
                    CreditedDays = 1.5m,
                    CreditedAtUtc = DateTime.UtcNow
                });
            }
        }

        await _context.SaveChangesAsync();
    }


    public async Task<LeaveBalanceResDto> AdminAddLeaveAsync(AdminAddLeaveDto dto)
    {
        var year = dto.Year ?? DateTime.UtcNow.Year;
        var employee = await _context.Employees.FindAsync(dto.EmployeeId);
        if (employee == null) throw new KeyNotFoundException("Employee not found.");

        var balance = await _context.LeaveBalances
            .FirstOrDefaultAsync(b => b.EmployeeId == dto.EmployeeId && b.LeaveType == dto.LeaveType && b.Year == year);

        if (balance == null)
        {
            balance = new LeaveBalance
            {
                EmployeeId = dto.EmployeeId,
                LeaveType = dto.LeaveType,
                Year = year,
                TotalAllowed = dto.Days,
                Used = 0m
            };
            _context.LeaveBalances.Add(balance);
        }
        else
        {
            balance.TotalAllowed += dto.Days;
        }

        await _context.SaveChangesAsync();

        return new LeaveBalanceResDto
        {
            LeaveType = balance.LeaveType,
            TotalAllowed = balance.TotalAllowed,
            Used = balance.Used,
            Available = balance.TotalAllowed - balance.Used
        };
    }

    private async Task<decimal> CalculateLeaveDaysAsync(
        DateOnly fromDate, DateOnly toDate, bool isHalfDay)
    {
        if (isHalfDay)
            return 0.5m;

        var holidays = await _context.Holidays
            .Where(h => h.Date >= fromDate && h.Date <= toDate)
            .Select(h => h.Date)
            .ToListAsync();

        var holidaySet = holidays.ToHashSet();
        decimal days = 0;

        for (var date = fromDate; date <= toDate; date = date.AddDays(1))
        {
            var isWeekday = date.DayOfWeek != DayOfWeek.Saturday &&
                            date.DayOfWeek != DayOfWeek.Sunday;

            if (isWeekday && !holidaySet.Contains(date))
                days++;
        }

        return days;
    }

    private async Task<LeaveResponseDto> MapLeaveAsync(int leaveId)
    {
        var leave = await _context.LeaveRequests
            .Include(l => l.Employee)
            .FirstAsync(l => l.Id == leaveId);

        var days = await CalculateLeaveDaysAsync(
            leave.FromDate, leave.ToDate, leave.IsHalfDay);

        return new LeaveResponseDto
        {
            Id = leave.Id,
            EmployeeId = leave.EmployeeId,
            EmployeeCode = leave.Employee?.EmployeeCode ?? string.Empty,
            EmployeeName = leave.Employee?.FullName ?? string.Empty,
            LeaveType = leave.LeaveType,
            FromDate = leave.FromDate,
            ToDate = leave.ToDate,
            DaysCount = days,
            IsHalfDay = leave.IsHalfDay,
            Reason = leave.Reason ?? string.Empty,
            AppliedOn = DateOnly.FromDateTime(leave.AppliedAtUtc),
            Remark = leave.Remark ?? string.Empty,
            Status = leave.Status.ToString()
        };
    }
}
