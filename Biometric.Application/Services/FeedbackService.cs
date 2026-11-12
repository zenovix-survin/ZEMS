using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Application.Services
{
    public class FeedbackService:IFeedbackService
    {
        private readonly AppDbContext _dbContext;
        public FeedbackService(AppDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        // Employee submits feedback
        public async Task<FeedbackResponse> SubmitAsync(
            int employeeId,
            SubmitFeedbackDto dto)
        {
            var employee = await _dbContext.Employees
                .AsNoTracking()
                .FirstOrDefaultAsync(e => e.Id == employeeId && e.IsActive);

            if (employee == null)
                throw new KeyNotFoundException("Employee not found or inactive.");

            var allowedCategories = new[]
            {
                "Suggestion",
                "Appreciation",
                "Workplace & Facilities",
                "Grievance",
                "General"
            };

            if (!allowedCategories.Contains(dto.Category))
                throw new ArgumentException("Invalid feedback category.");

            var feedback = new Feedback
            {
                

                // Do not persist employee identity for anonymous feedback
                EmployeeId = dto.IsAnonymous ? null : employee.Id,
                EmployeeName = dto.IsAnonymous ? null : employee.FullName,
                EmployeeCode = dto.IsAnonymous ? null : employee.EmployeeCode,
                Department = dto.IsAnonymous ? null : employee.Department,

                Category = dto.Category.Trim(),
                Subject = dto.Subject.Trim(),
                Message = dto.Message.Trim(),
                Rating = dto.Rating,
                IsAnonymous = dto.IsAnonymous,

                SubmittedAtUtc = DateTime.UtcNow,
                Status = "New"
            };

            _dbContext.EmployeeFeedbacks.Add(feedback);
            await _dbContext.SaveChangesAsync();

            return MapToResponse(feedback);
        }

      
        public async Task<List<FeedbackResponse>> GetAllAsync()
        {
            return await _dbContext.EmployeeFeedbacks
                .AsNoTracking()
                .OrderByDescending(f => f.SubmittedAtUtc)
                .Select(f => new FeedbackResponse
                {
                    Id = f.Id,
                    EmployeeId = f.EmployeeId,
                    EmployeeName = f.EmployeeName,
                    EmployeeCode = f.EmployeeCode,
                    Department = f.Department,

                    Category = f.Category,
                    Subject = f.Subject,
                    Message = f.Message,
                    Rating = f.Rating,
                    IsAnonymous = f.IsAnonymous,

                    SubmittedAt = f.SubmittedAtUtc,
                    Status = f.Status,
                    AdminNotes = f.AdminNotes
                })
                .ToListAsync();
        }

        
        public async Task<bool> UpdateStatusAsync(
            int id,
            UpdateFeedback dto)
        {
            var feedback = await _dbContext.EmployeeFeedbacks
                .FirstOrDefaultAsync(f => f.Id == id);

            if (feedback == null)
                return false;

            feedback.Status = dto.Status;
            feedback.AdminNotes = dto.AdminNotes?.Trim();

            await _dbContext.SaveChangesAsync();

            return true;
        }

       
        public async Task<bool> DeleteAsync(int id)
        {
            var feedback = await _dbContext.EmployeeFeedbacks
                .FirstOrDefaultAsync(f => f.Id == id);

            if (feedback == null)
                return false;

            _dbContext.EmployeeFeedbacks.Remove(feedback);
            await _dbContext.SaveChangesAsync();

            return true;
        }

        private static FeedbackResponse MapToResponse(
            Feedback feedback)
        {
            return new FeedbackResponse
            {
                Id = feedback.Id,
                EmployeeId = feedback.EmployeeId,
                EmployeeName = feedback.EmployeeName,
                EmployeeCode = feedback.EmployeeCode,
                Department = feedback.Department,

                Category = feedback.Category,
                Subject = feedback.Subject,
                Message = feedback.Message,
                Rating = feedback.Rating,
                IsAnonymous = feedback.IsAnonymous,

                SubmittedAt = feedback.SubmittedAtUtc,
                Status = feedback.Status,
                AdminNotes = feedback.AdminNotes
            };
        }
    }
}
