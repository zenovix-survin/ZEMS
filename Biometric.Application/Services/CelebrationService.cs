using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace BiometricSystem.Biometric.Application.Services
{
    public class CelebrationService : ICelebrationService
    {
        private readonly AppDbContext _context;
        private readonly ILogger<CelebrationService> _logger;

        public CelebrationService(AppDbContext context, ILogger<CelebrationService> logger)
        {
            _context = context;
            _logger = logger;
        }

        private static DateOnly GetCurrentDate(DateOnly? overrideDate = null)
        {
            if (overrideDate.HasValue) return overrideDate.Value;
            var tz = TimeZoneInfo.FindSystemTimeZoneById(
                OperatingSystem.IsWindows() ? "India Standard Time" : "Asia/Kolkata");
            return DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, tz));
        }

        public async Task<CelebrationPostResponseDto> PublishRecognitionAsync(
      PublishRecognitionDto dto)
        {
            if (dto.EmployeeIds == null || dto.EmployeeIds.Count == 0)
            {
                throw new ArgumentException("Please select at least one employee.");
            }

            var distinctIds = dto.EmployeeIds.Distinct().ToList();
            var recognizedEmployees = await _context.Employees
                .Where(e => distinctIds.Contains(e.Id) && e.IsActive)
                .ToListAsync();

            if (recognizedEmployees.Count == 0)
            {
                throw new InvalidOperationException("None of the selected employee IDs correspond to active employees.");
            }

            string posterName = dto.PostedByName?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(posterName) && dto.PostedByEmployeeId.HasValue)
            {
                var poster = await _context.Employees.FindAsync(dto.PostedByEmployeeId.Value);
                posterName = poster?.FullName ?? "Employee";
            }
            if (string.IsNullOrWhiteSpace(posterName))
            {
                posterName = "Management";
            }

            var postDate = dto.PostDate ?? GetCurrentDate();

            var post = new CelebrationPost
            {
                Type = dto.Type,
                Title = dto.Title.Trim(),
                Message = dto.AppreciationMessage.Trim(),
                PostedByEmployeeId = dto.PostedByEmployeeId,
                PostedByName = posterName,
                PostDate = postDate,
                CreatedAt = DateTime.UtcNow
            };

            foreach (var emp in recognizedEmployees)
            {
                post.RecognizedEmployees.Add(new CelebrationPostEmployee
                {
                    CelebrationPost = post,
                    EmployeeId = emp.Id
                });
            }

            _context.CelebrationPosts.Add(post);
            await _context.SaveChangesAsync();

            return new CelebrationPostResponseDto
            {
                Id = post.Id,
                Type = post.Type,
                Title = post.Title,
                Message = post.Message,
                PostedByEmployeeId = post.PostedByEmployeeId,
                PostedByName = post.PostedByName,
                PostDate = post.PostDate,
                CreatedAt = post.CreatedAt,
                Employees = recognizedEmployees.Select(e => new RecognizedEmployeeDto
                {
                    EmployeeId = e.Id,
                    EmployeeCode = e.EmployeeCode,
                    FullName = e.FullName ?? string.Empty,
                    Department = e.Department,
                    Designation = e.Designation
                }).ToList()
            };
        }

        public async Task GenerateDailyCelebrationPostsAsync(DateOnly? targetDate = null)
        {
            var today = GetCurrentDate(targetDate);

            var activeEmployees = await _context.Employees
                .AsNoTracking()
                .Where(e => e.IsActive)
                .ToListAsync();

            var newPosts = new List<CelebrationPost>();

            // 1. Process Automatic Birthday Wishes
            foreach (var emp in activeEmployees.Where(e => e.DateOfBirth.HasValue))
            {
                var dob = emp.DateOfBirth!.Value;
                bool isBirthdayToday = (dob.Month == today.Month && dob.Day == today.Day) ||
                                       (dob.Month == 2 && dob.Day == 29 && !DateTime.IsLeapYear(today.Year) && today.Month == 2 && today.Day == 28);

                if (isBirthdayToday)
                {
                    // Check if already posted for this employee this year
                    bool alreadyPosted = await _context.CelebrationPostEmployees
                        .AnyAsync(cpe => cpe.EmployeeId == emp.Id
                                      && cpe.CelebrationPost.Type == CelebrationType.Birthday
                                      && cpe.CelebrationPost.PostDate.Year == today.Year);

                    if (!alreadyPosted)
                    {
                        var bdayPost = new CelebrationPost
                        {
                            Type = CelebrationType.Birthday,
                            Title = $"Happy Birthday, {emp.FullName}!",
                            Message = $"Wishing {emp.FullName} a very Happy Birthday! May your special day be filled with happiness, health, and great achievements. Best wishes from the entire team!",
                            PostedByName = "HR Department",
                            PostDate = today,
                            CreatedAt = DateTime.UtcNow
                        };
                        bdayPost.RecognizedEmployees.Add(new CelebrationPostEmployee
                        {
                            CelebrationPost = bdayPost,
                            EmployeeId = emp.Id
                        });
                        newPosts.Add(bdayPost);
                    }
                }
            }

            // 2. Process Automatic Work Anniversary Wishes
            foreach (var emp in activeEmployees)
            {
                var doj = emp.JoinDate;
                int years = today.Year - doj.Year;

                bool isAnniversaryToday = (doj.Month == today.Month && doj.Day == today.Day) ||
                                          (doj.Month == 2 && doj.Day == 29 && !DateTime.IsLeapYear(today.Year) && today.Month == 2 && today.Day == 28);

                if (years >= 1 && isAnniversaryToday)
                {
                    // Check if already posted for this employee this year
                    bool alreadyPosted = await _context.CelebrationPostEmployees
                        .AnyAsync(cpe => cpe.EmployeeId == emp.Id
                                      && cpe.CelebrationPost.Type == CelebrationType.WorkAnniversary
                                      && cpe.CelebrationPost.PostDate.Year == today.Year);

                    if (!alreadyPosted)
                    {
                        string yearLabel = years == 1 ? "1 year" : $"{years} years";
                        string ordinal = GetOrdinal(years);

                        var anniPost = new CelebrationPost
                        {
                            Type = CelebrationType.WorkAnniversary,
                            Title = $"Happy {ordinal} Work Anniversary, {emp.FullName}!",
                            Message = $"Congratulations to {emp.FullName} on completing {yearLabel} with our organization! Thank you for your hard work, commitment, and valuable contributions to our continued growth.",
                            PostedByName = "HR Department",
                            PostDate = today,
                            CreatedAt = DateTime.UtcNow
                        };
                        anniPost.RecognizedEmployees.Add(new CelebrationPostEmployee
                        {
                            CelebrationPost = anniPost,
                            EmployeeId = emp.Id
                        });
                        newPosts.Add(anniPost);
                    }
                }
            }

            if (newPosts.Count > 0)
            {
                _context.CelebrationPosts.AddRange(newPosts);
                await _context.SaveChangesAsync();
                _logger.LogInformation("Generated {Count} celebration posts for {Date}.", newPosts.Count, today);
            }
        }

        public async Task<List<CelebrationPostResponseDto>> GetCelebrationPostsAsync(DateOnly? date = null, CelebrationType? type = null)
        {
            // Auto generate daily posts if needed for the requested date (or today)
            await GenerateDailyCelebrationPostsAsync(date);

            var query = _context.CelebrationPosts
                .AsNoTracking()
                .Include(p => p.RecognizedEmployees)
                    .ThenInclude(re => re.Employee)
                .AsQueryable();

            if (date.HasValue)
            {
                query = query.Where(p => p.PostDate == date.Value);
            }

            if (type.HasValue)
            {
                query = query.Where(p => p.Type == type.Value);
            }

            var posts = await query
                .OrderByDescending(p => p.PostDate)
                .ThenByDescending(p => p.CreatedAt)
                .Select(p => new CelebrationPostResponseDto
                {
                    Id = p.Id,
                    Type = p.Type,
                    Title = p.Title,
                    Message = p.Message,
                    PostedByEmployeeId = p.PostedByEmployeeId,
                    PostedByName = p.PostedByName,
                    PostDate = p.PostDate,
                    CreatedAt = p.CreatedAt,
                    Employees = p.RecognizedEmployees.Select(re => new RecognizedEmployeeDto
                    {
                        EmployeeId = re.Employee.Id,
                        EmployeeCode = re.Employee.EmployeeCode,
                        FullName = re.Employee.FullName ?? string.Empty,
                        Department = re.Employee.Department,
                        Designation = re.Employee.Designation
                    }).ToList()
                })
                .ToListAsync();

            return posts;
        }

        public async Task<List<CelebrationPostResponseDto>> GetTodayWishesAsync()
        {
            var today = GetCurrentDate();
            return await GetCelebrationPostsAsync(date: today);
        }

        public async Task<List<CelebrationNotificationDto>> GetAdminCelebrationNotificationsAsync(int daysInAdvance = 7, DateOnly? referenceDate = null)
        {
            var today = GetCurrentDate(referenceDate);

            var activeEmployees = await _context.Employees
                .AsNoTracking()
                .Where(e => e.IsActive)
                .ToListAsync();

            var notifications = new List<CelebrationNotificationDto>();

            foreach (var emp in activeEmployees)
            {
                // 1. Birthday Check
                if (emp.DateOfBirth.HasValue)
                {
                    var dob = emp.DateOfBirth.Value;
                    int bdayYear = today.Year;
                    int bdayDay = dob.Day;
                    int bdayMonth = dob.Month;

                    if (bdayMonth == 2 && bdayDay == 29 && !DateTime.IsLeapYear(bdayYear))
                        bdayDay = 28;

                    var nextBday = new DateOnly(bdayYear, bdayMonth, bdayDay);
                    if (nextBday < today)
                    {
                        bdayYear++;
                        bdayDay = dob.Day;
                        if (bdayMonth == 2 && bdayDay == 29 && !DateTime.IsLeapYear(bdayYear))
                            bdayDay = 28;
                        nextBday = new DateOnly(bdayYear, bdayMonth, bdayDay);
                    }

                    int daysRemaining = nextBday.DayNumber - today.DayNumber;
                    if (daysRemaining >= 0 && daysRemaining <= daysInAdvance)
                    {
                        string timeText = daysRemaining == 0 ? "today" :
                                          daysRemaining == 1 ? "tomorrow" :
                                          daysRemaining == 7 ? "in 1 week" : $"in {daysRemaining} days";

                        notifications.Add(new CelebrationNotificationDto
                        {
                            EmployeeId = emp.Id,
                            EmployeeCode = emp.EmployeeCode,
                            FullName = emp.FullName ?? string.Empty,
                            Department = emp.Department,
                            Designation = emp.Designation,
                            EventType = "Birthday",
                            OriginalDate = dob,
                            UpcomingEventDate = nextBday,
                            DaysRemaining = daysRemaining,
                            YearsCompleted = null,
                            Title = $"Upcoming Birthday: {emp.FullName}",
                            Message = $"{emp.FullName}'s birthday is {timeText} on {nextBday:dd MMM yyyy}.",
                            IsOneWeekNotice = daysRemaining == 7
                        });
                    }
                }

                // 2. Work Anniversary Check
                var doj = emp.JoinDate;
                int anniYear = today.Year;
                int anniDay = doj.Day;
                int anniMonth = doj.Month;

                if (anniMonth == 2 && anniDay == 29 && !DateTime.IsLeapYear(anniYear))
                    anniDay = 28;

                var nextAnni = new DateOnly(anniYear, anniMonth, anniDay);
                if (nextAnni < today)
                {
                    anniYear++;
                    anniDay = doj.Day;
                    if (anniMonth == 2 && anniDay == 29 && !DateTime.IsLeapYear(anniYear))
                        anniDay = 28;
                    nextAnni = new DateOnly(anniYear, anniMonth, anniDay);
                }

                int years = nextAnni.Year - doj.Year;
                if (years >= 1)
                {
                    int daysRemaining = nextAnni.DayNumber - today.DayNumber;
                    if (daysRemaining >= 0 && daysRemaining <= daysInAdvance)
                    {
                        string timeText = daysRemaining == 0 ? "today" :
                                          daysRemaining == 1 ? "tomorrow" :
                                          daysRemaining == 7 ? "in 1 week" : $"in {daysRemaining} days";

                        string ordinal = GetOrdinal(years);

                        notifications.Add(new CelebrationNotificationDto
                        {
                            EmployeeId = emp.Id,
                            EmployeeCode = emp.EmployeeCode,
                            FullName = emp.FullName ?? string.Empty,
                            Department = emp.Department,
                            Designation = emp.Designation,
                            EventType = "WorkAnniversary",
                            OriginalDate = doj,
                            UpcomingEventDate = nextAnni,
                            DaysRemaining = daysRemaining,
                            YearsCompleted = years,
                            Title = $"Upcoming {ordinal} Work Anniversary: {emp.FullName}",
                            Message = $"{emp.FullName} will celebrate {years} {(years == 1 ? "year" : "years")} with the company {timeText} on {nextAnni:dd MMM yyyy}.",
                            IsOneWeekNotice = daysRemaining == 7
                        });
                    }
                }
            }

            return notifications
                .OrderBy(n => n.DaysRemaining)
                .ThenBy(n => n.UpcomingEventDate)
                .ToList();
        }

        private static string GetOrdinal(int number)
        {
            if (number <= 0) return number.ToString();
            switch (number % 100)
            {
                case 11:
                case 12:
                case 13:
                    return $"{number}th";
            }
            return (number % 10) switch
            {
                1 => $"{number}st",
                2 => $"{number}nd",
                3 => $"{number}rd",
                _ => $"{number}th"
            };
        }
    }
}
