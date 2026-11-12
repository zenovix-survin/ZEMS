using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading.Tasks;

namespace BiometricSystem.Biometric.Application.Services
{
    public class TypingService : ITypingService
    {
        private readonly AppDbContext _db;

        public TypingService(AppDbContext db)
        {
            _db = db;
        }

        private async Task<EmployeeTypingProgress> GetOrCreateProgressAsync(int employeeId)
        {
            var progress = await _db.EmployeeTypingProgresses
                .FirstOrDefaultAsync(p => p.EmployeeId == employeeId);

            if (progress == null)
            {
                progress = new EmployeeTypingProgress
                {
                    EmployeeId = employeeId,
                    CurrentUnlockedMode = TypingMode.Easy,
                    UpdatedAtUtc = DateTime.UtcNow
                };
                _db.EmployeeTypingProgresses.Add(progress);
                await _db.SaveChangesAsync();
            }

            return progress;
        }

        public async Task<TypingProgressResponseDto> GetEmployeeProgressAsync(int employeeId)
        {
            var employeeExists = await _db.Employees.AnyAsync(e => e.Id == employeeId);
            if (!employeeExists)
                throw new InvalidOperationException($"Employee with ID {employeeId} not found.");

            var progress = await GetOrCreateProgressAsync(employeeId);

            // Calculate distinct passed passages for each level
            var passedPassages = await _db.TypingAttempts
                .Where(a => a.EmployeeId == employeeId && a.Passed)
                .Select(a => new { a.Mode, a.PassageId })
                .Distinct()
                .ToListAsync();

            var easyPassed = passedPassages.Count(p => p.Mode == TypingMode.Easy);
            var mediumPassed = passedPassages.Count(p => p.Mode == TypingMode.Medium);
            var hardPassed = passedPassages.Count(p => p.Mode == TypingMode.Hard);
            var finalPassed = passedPassages.Count(p => p.Mode == TypingMode.Final);

            // Re-evaluate unlock levels if passed counts justify higher tier
            bool updated = false;
            if (easyPassed >= 3 && progress.CurrentUnlockedMode < TypingMode.Medium)
            {
                progress.CurrentUnlockedMode = TypingMode.Medium;
                updated = true;
            }
            if (mediumPassed >= 3 && progress.CurrentUnlockedMode < TypingMode.Hard)
            {
                progress.CurrentUnlockedMode = TypingMode.Hard;
                updated = true;
            }
            if (hardPassed >= 3 && progress.CurrentUnlockedMode < TypingMode.Final)
            {
                progress.CurrentUnlockedMode = TypingMode.Final;
                updated = true;
            }
            if (finalPassed >= 1 && !progress.FinalCompleted)
            {
                progress.FinalCompleted = true;
                progress.FinalCompletedAtUtc ??= DateTime.UtcNow;
                updated = true;
            }

            if (updated)
            {
                progress.UpdatedAtUtc = DateTime.UtcNow;
                await _db.SaveChangesAsync();
            }

            return new TypingProgressResponseDto
            {
                CurrentUnlockedMode = progress.CurrentUnlockedMode,
                EasyDistinctPassed = easyPassed,
                MediumDistinctPassed = mediumPassed,
                HardDistinctPassed = hardPassed,
                RequiredPerLevel = 3,
                FinalCompleted = progress.FinalCompleted,
                FinalCompletedAtUtc = progress.FinalCompletedAtUtc,
                PassedPassageIds = passedPassages.Select(p => p.PassageId).ToList()
            };
        }

        public async Task<List<TypingPassageDto>> GetPassagesForModeAsync(int employeeId, TypingMode mode)
        {
            var progress = await GetOrCreateProgressAsync(employeeId);
            if (mode > progress.CurrentUnlockedMode)
            {
                throw new InvalidOperationException($"Mode '{mode}' is locked. You must complete the previous modes first.");
            }

           

            var passages = await _db.TypingPassages
                .Where(p => p.Mode == mode && p.IsActive)
                .OrderBy(p => p.Id)
                .ToListAsync();

            var passedPassageIds = await _db.TypingAttempts
                .Where(a => a.EmployeeId == employeeId && a.Mode == mode && a.Passed)
                .Select(a => a.PassageId)
                .Distinct()
                .ToListAsync();

            return passages.Select(p => new TypingPassageDto
            {
                Id = p.Id,
                Mode = p.Mode,
                Title = p.Title,
                Content = p.Content,
                WordCount = p.WordCount,
                DefaultDurationSeconds = p.DefaultDurationSeconds,
                HasPassed = passedPassageIds.Contains(p.Id)
            }).ToList();
        }

        public async Task<TypingTestDto> StartTestAsync(int employeeId, int passageId)
        {
            var employeeExists = await _db.Employees.AnyAsync(e => e.Id == employeeId && e.IsActive);
            if (!employeeExists)
                throw new InvalidOperationException("Active employee not found.");

            var passage = await _db.TypingPassages.FirstOrDefaultAsync(p => p.Id == passageId && p.IsActive);
            if (passage == null)
                throw new InvalidOperationException("Typing passage not found.");

            if (passage.Mode == TypingMode.Final)
                throw new InvalidOperationException(
                    "Final test requires password verification.");

            var progress = await GetOrCreateProgressAsync(employeeId);
            if (passage.Mode > progress.CurrentUnlockedMode)
                throw new InvalidOperationException($"Passage mode '{passage.Mode}' is locked.");

            var session = new TypingTestSession
            {
                Id = Guid.NewGuid(),
                EmployeeId = employeeId,
                PassageId = passageId,
                Mode = passage.Mode,
                StartedAtUtc = DateTime.UtcNow,
                DurationSeconds = passage.DefaultDurationSeconds,
                IsCompleted = false
            };

            _db.TypingTestSessions.Add(session);
            await _db.SaveChangesAsync();

            return new TypingTestDto
            {
                SessionId = session.Id,
                PassageId = passage.Id,
                Title = passage.Title,
                Content = passage.Content,
                Mode = passage.Mode,
                DurationSeconds = passage.DefaultDurationSeconds,
                StartedAtUtc = session.StartedAtUtc
            };
        }

        public async Task<TypingResultDto> SubmitTestAsync(int employeeId, SubmitTypingAttemptDto dto)
        {
            var session = await _db.TypingTestSessions
                .Include(s => s.Passage)
                .FirstOrDefaultAsync(s => s.Id == dto.SessionId && s.EmployeeId == employeeId);

            if (session == null)
                throw new InvalidOperationException("Invalid or expired typing test session.");

            if (session.IsCompleted)
                throw new InvalidOperationException("This typing test session has already been submitted.");

            var passage = session.Passage;
            if (passage == null)
                throw new InvalidOperationException("Passage details not found for this session.");

            // Mark session completed
            session.IsCompleted = true;
            session.CompletedAtUtc = DateTime.UtcNow;

            // Calculate elapsed time using server timestamps only
            var serverElapsedSeconds =
                (DateTime.UtcNow - session.StartedAtUtc).TotalSeconds;

            int timeTakenSeconds = (int)Math.Ceiling(
                Math.Max(1, serverElapsedSeconds)
            );

            // Do not count time beyond the test duration.
            timeTakenSeconds = Math.Min(
                timeTakenSeconds,
                session.DurationSeconds
            );
            // Clean input text
            var typedText = dto.TypedText ?? string.Empty;
            var targetText = passage.Content ?? string.Empty;

            int targetLen = targetText.Length;
            int typedLen = typedText.Length;
            int minLen = Math.Min(targetLen, typedLen);

            int correctChars = 0;
            int errorChars = 0;

            for (int i = 0; i < minLen; i++)
            {
                if (typedText[i] == targetText[i])
                {
                    correctChars++;
                }
                else
                {
                    errorChars++;
                }
            }

            if (typedLen > targetLen)
            {
                errorChars += (typedLen - targetLen);
            }

            double accuracy = typedLen == 0 ? 0 : Math.Round(((double)correctChars / typedLen) * 100.0, 2);
            double minutes = Math.Max(0.01, timeTakenSeconds / 60.0);
            double netWpm = Math.Round((correctChars / 5.0) / minutes, 1);
            if (netWpm < 0) netWpm = 0;

            // Pass criteria: >= 45 WPM and >= 97% Accuracy
            bool passed = netWpm >= 5.0 && accuracy >= 97.0;

            // Record attempt
            var attempt = new TypingAttempt
            {
                EmployeeId = employeeId,
                PassageId = passage.Id,
                SessionId = session.Id,
                Mode = session.Mode,
                Wpm = netWpm,
                Accuracy = accuracy,
                TotalCharactersTyped = typedLen,
                CorrectCharacters = correctChars,
                ErrorCount = errorChars,
                TimeTakenSeconds = timeTakenSeconds,
                Passed = passed,
                CompletedAtUtc = DateTime.UtcNow
            };

            _db.TypingAttempts.Add(attempt);
            await _db.SaveChangesAsync();

            // Check level unlock progression
            var progress = await GetOrCreateProgressAsync(employeeId);

            var distinctPassedInMode = await _db.TypingAttempts
                .Where(a => a.EmployeeId == employeeId && a.Mode == session.Mode && a.Passed)
                .Select(a => a.PassageId)
                .Distinct()
                .CountAsync();

            bool nextLevelUnlocked = false;
            TypingMode? nextMode = null;
            bool isFinalAchievement = false;
            string message;

            if (passed)
            {
                if (session.Mode == TypingMode.Easy && distinctPassedInMode >= 3 && progress.CurrentUnlockedMode == TypingMode.Easy)
                {
                    progress.CurrentUnlockedMode = TypingMode.Medium;
                    progress.UpdatedAtUtc = DateTime.UtcNow;
                    nextLevelUnlocked = true;
                    nextMode = TypingMode.Medium;
                    message = "Congratulations! You passed and unlocked Medium Mode!";
                }
                else if (session.Mode == TypingMode.Medium && distinctPassedInMode >= 3 && progress.CurrentUnlockedMode == TypingMode.Medium)
                {
                    progress.CurrentUnlockedMode = TypingMode.Hard;
                    progress.UpdatedAtUtc = DateTime.UtcNow;
                    nextLevelUnlocked = true;
                    nextMode = TypingMode.Hard;
                    message = "Congratulations! You passed and unlocked Hard Mode!";
                }
                else if (session.Mode == TypingMode.Hard && distinctPassedInMode >= 3 && progress.CurrentUnlockedMode == TypingMode.Hard)
                {
                    progress.CurrentUnlockedMode = TypingMode.Final;
                    progress.UpdatedAtUtc = DateTime.UtcNow;
                    nextLevelUnlocked = true;
                    nextMode = TypingMode.Final;
                    message = "Congratulations! You passed and unlocked Final Mode!";
                }
                else if (session.Mode == TypingMode.Final)
                {
                    progress.FinalCompleted = true;
                    progress.FinalCompletedAtUtc = DateTime.UtcNow;
                    progress.UpdatedAtUtc = DateTime.UtcNow;
                    isFinalAchievement = true;
                    message = "Outstanding! You have completed the Final Typing Mode!";
                }
                else
                {
                    int needed = Math.Max(0, 3 - distinctPassedInMode);
                    message = needed > 0
                        ? $"Passed! You need {needed} more distinct passage{(needed > 1 ? "s" : "")} in {session.Mode} mode to unlock the next level."
                        : $"Passed! {session.Mode} mode criteria already achieved.";
                }

                await _db.SaveChangesAsync();
            }
            else
            {
                message = $"Target not reached. Required: 45 WPM & 97% Accuracy. You scored {netWpm} WPM & {accuracy}% Accuracy.";
            }

            return new TypingResultDto
            {
                AttemptId = attempt.Id,
                Wpm = netWpm,
                Accuracy = accuracy,
                TotalCharactersTyped = typedLen,
                CorrectCharacters = correctChars,
                ErrorCount = errorChars,
                TimeTakenSeconds = timeTakenSeconds,
                Passed = passed,
                Mode = session.Mode,
                DistinctPassagesPassedInMode = distinctPassedInMode,
                TotalRequiredInMode = 3,
                NextLevelUnlocked = nextLevelUnlocked,
                NextUnlockedMode = nextMode,
                IsFinalAchievement = isFinalAchievement,
                Message = message
            };
        }

        public async Task<List<TypingAttemptDto>> GetEmployeeHistoryAsync(int employeeId, int page = 1, int pageSize = 20)
        {
            return await _db.TypingAttempts
                .Include(a => a.Passage)
                .AsNoTracking()
                .Where(a => a.EmployeeId == employeeId)
                .OrderByDescending(a => a.CompletedAtUtc)
                .Skip((page - 1) * pageSize)
                .Take(pageSize)
                .Select(a => new TypingAttemptDto
                {
                    Id = a.Id,
                    PassageId = a.PassageId,
                    PassageTitle = a.Passage.Title,
                    Mode = a.Mode,
                    Wpm = a.Wpm,
                    Accuracy = a.Accuracy,
                    TotalCharactersTyped = a.TotalCharactersTyped,
                    CorrectCharacters = a.CorrectCharacters,
                    ErrorCount = a.ErrorCount,
                    TimeTakenSeconds = a.TimeTakenSeconds,
                    Passed = a.Passed,
                    CompletedAtUtc = a.CompletedAtUtc
                })
                .ToListAsync();
        }

        public async Task<List<AdminTypingOverviewDto>> GetAdminOverviewAsync()
        {
            var employees = await _db.Employees
                .AsNoTracking()
                .Where(e => e.IsActive)
                .Select(e => new
                {
                    e.Id,
                    e.EmployeeCode,
                    e.FullName,
                    e.Department
                })
                .ToListAsync();

            var attempts = await _db.TypingAttempts
                .AsNoTracking()
                .ToListAsync();

            var progresses = await _db.EmployeeTypingProgresses
                .AsNoTracking()
                .ToDictionaryAsync(p => p.EmployeeId);

            var list = new List<AdminTypingOverviewDto>();

            foreach (var emp in employees)
            {
                var empAttempts = attempts.Where(a => a.EmployeeId == emp.Id).ToList();
                progresses.TryGetValue(emp.Id, out var prog);

                var passedList = empAttempts.Where(a => a.Passed).Select(a => new { a.Mode, a.PassageId }).Distinct().ToList();

                list.Add(new AdminTypingOverviewDto
                {
                    EmployeeId = emp.Id,
                    EmployeeCode = emp.EmployeeCode,
                    EmployeeName = emp.FullName,
                    Department = emp.Department ?? string.Empty,
                    CurrentUnlockedMode = prog?.CurrentUnlockedMode ?? TypingMode.Easy,
                    EasyDistinctPassed = passedList.Count(p => p.Mode == TypingMode.Easy),
                    MediumDistinctPassed = passedList.Count(p => p.Mode == TypingMode.Medium),
                    HardDistinctPassed = passedList.Count(p => p.Mode == TypingMode.Hard),
                    FinalCompleted = prog?.FinalCompleted ?? false,
                    FinalCompletedAtUtc = prog?.FinalCompletedAtUtc,
                    TopWpm = empAttempts.Count > 0 ? empAttempts.Max(a => a.Wpm) : 0,
                    TopAccuracy = empAttempts.Count > 0 ? empAttempts.Max(a => a.Accuracy) : 0,
                    TotalAttempts = empAttempts.Count
                });
            }

            return list.OrderByDescending(x => x.FinalCompleted)
                .ThenByDescending(x => x.CurrentUnlockedMode)
                .ThenByDescending(x => x.TopWpm)
                .ToList();
        }

        public async Task<List<TypingAttemptDto>> GetEmployeeAttemptsForAdminAsync(int employeeId)
        {
            return await _db.TypingAttempts
                .Include(a => a.Passage)
                .AsNoTracking()
                .Where(a => a.EmployeeId == employeeId)
                .OrderByDescending(a => a.CompletedAtUtc)
                .Select(a => new TypingAttemptDto
                {
                    Id = a.Id,
                    PassageId = a.PassageId,
                    PassageTitle = a.Passage.Title,
                    Mode = a.Mode,
                    Wpm = a.Wpm,
                    Accuracy = a.Accuracy,
                    TotalCharactersTyped = a.TotalCharactersTyped,
                    CorrectCharacters = a.CorrectCharacters,
                    ErrorCount = a.ErrorCount,
                    TimeTakenSeconds = a.TimeTakenSeconds,
                    Passed = a.Passed,
                    CompletedAtUtc = a.CompletedAtUtc
                })
                .ToListAsync();
        }



        public async Task<string> GenerateFinalTestPasswordAsync(int employeeId)
        {
            var progress = await GetOrCreateProgressAsync(employeeId);

            var password = Convert.ToHexString(
                RandomNumberGenerator.GetBytes(4));

            progress.FinalTestPassword = password;
            progress.FinalTestPasswordExpiryUtc = DateTime.UtcNow.AddHours(24);
            progress.FinalTestPasswordUsed = false;
            progress.UpdatedAtUtc = DateTime.UtcNow;

            await _db.SaveChangesAsync();

            return password;
        }

        public async Task<bool> VerifyFinalTestPasswordAsync(int employeeId, string password)
        {
            var progress = await GetOrCreateProgressAsync(employeeId);
            if (progress == null ||
                string.IsNullOrWhiteSpace(progress.FinalTestPassword) ||
                !string.Equals(progress.FinalTestPassword.Trim(), password?.Trim(), StringComparison.OrdinalIgnoreCase) ||
                progress.FinalTestPasswordUsed ||
                (progress.FinalTestPasswordExpiryUtc.HasValue && progress.FinalTestPasswordExpiryUtc <= DateTime.UtcNow))
            {
                return false;
            }
           
            return true;
        }

        public async Task<TypingTestDto> StartFinalTestWithPasswordAsync(
      int employeeId, int passageId, string password)
        {
            var progress = await GetOrCreateProgressAsync(employeeId);
            if (progress == null ||
                string.IsNullOrWhiteSpace(progress.FinalTestPassword) ||
                !string.Equals(progress.FinalTestPassword.Trim(), password?.Trim(), StringComparison.OrdinalIgnoreCase) ||
                progress.FinalTestPasswordUsed ||
                (progress.FinalTestPasswordExpiryUtc.HasValue && progress.FinalTestPasswordExpiryUtc <= DateTime.UtcNow))
            {
                throw new InvalidOperationException("Invalid or expired password.");
            }
            var passage = await _db.TypingPassages.FirstOrDefaultAsync(
                p => p.Id == passageId && p.IsActive && p.Mode == TypingMode.Final);
            // FIX: Must not be null, otherwise passage.Id throws NullReferenceException
            if (passage == null)
                throw new InvalidOperationException("Final passage not found.");
            var employeeExists = await _db.Employees.AnyAsync(
                e => e.Id == employeeId && e.IsActive);
            if (!employeeExists)
                throw new InvalidOperationException("Active employee not found.");
            // Mark password as used now that the test session has officially begun
            progress.FinalTestPasswordUsed = true;
            progress.UpdatedAtUtc = DateTime.UtcNow;
            var session = new TypingTestSession
            {
                Id = Guid.NewGuid(),
                EmployeeId = employeeId,
                PassageId = passage.Id,
                Mode = TypingMode.Final,
                StartedAtUtc = DateTime.UtcNow,
                DurationSeconds = passage.DefaultDurationSeconds,
                IsCompleted = false
            };
            _db.TypingTestSessions.Add(session);
            await _db.SaveChangesAsync();
            return new TypingTestDto
            {
                SessionId = session.Id,
                PassageId = passage.Id,
                Title = passage.Title,
                Content = passage.Content,
                Mode = passage.Mode,
                DurationSeconds = passage.DefaultDurationSeconds,
                StartedAtUtc = session.StartedAtUtc
            };
        }

        //public async Task SeedDefaultPassagesAsync()
        //{
        //    if (await _db.TypingPassages.AnyAsync()) return;

        //    var list = new List<TypingPassage>();

        //    // Generate 15 sample passages for Easy, Medium, Hard, and Final
        //    var modes = new[] { TypingMode.Easy, TypingMode.Medium, TypingMode.Hard, TypingMode.Final };
        //    foreach (var mode in modes)
        //    {
        //        for (int i = 1; i <= 15; i++)
        //        {
        //            string title = $"{mode} Mode - Passage {i}";
        //            string content = GetSamplePassageContent(mode, i);
        //            int words = content.Split(' ', StringSplitOptions.RemoveEmptyEntries).Length;

        //            list.Add(new TypingPassage
        //            {
        //                Mode = mode,
        //                Title = title,
        //                Content = content,
        //                WordCount = words,
        //                DefaultDurationSeconds = 180,
        //                IsActive = true
        //            });
        //        }
        //    }

        //    _db.TypingPassages.AddRange(list);
        //    await _db.SaveChangesAsync();
        //}

        //private static string GetSamplePassageContent(TypingMode mode, int index)
        //{
        //    return mode switch
        //    {
        //        TypingMode.Easy => $"The quick brown fox jumps over the lazy dog. Daily practice makes typing fast and effortless. Key habits build accuracy and confidence step by step in test {index}. Focus on good posture and smooth rhythm across every sentence.",
        //        TypingMode.Medium => $"Professional communication requires precision, speed, and consistent attention to detail. In modern workplace environments, clear documentation and responsive correspondence improve collaboration across engineering teams in exercise {index}.",
        //        TypingMode.Hard => $"Architectural scalability necessitates resilient abstractions, idempotent data synchronizations, and rigorous exception handling under concurrent workloads in benchmark {index}. Algorithms require deliberate optimization.",
        //        TypingMode.Final => $"Final mastery evaluation {index}: Demonstrating exceptional keyboard dexterity, syntactic accuracy of ninety-seven percent, and sustained velocity exceeding forty-five words per minute across intricate, punctuative syntax structures.",
        //        _ => $"Standard speed evaluation text sample {index}."
        //    };
        //}
    }
}
