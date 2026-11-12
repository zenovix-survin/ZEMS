using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using BCrypt.Net;

namespace BiometricSystem.Biometric.Application.Services
{
    public class EmployeeService : IEmployeeService
    {
        private readonly AppDbContext _dbContext;

        public EmployeeService(AppDbContext dbContext)
        {
            _dbContext = dbContext;
        }

        public async Task<List<EmployeeResponseDto>> GetAllAsync()
        {
            return await _dbContext.Employees
                .AsNoTracking() //disabling tracking reduces memory usage and speeds up the query.
                .Select(e => new EmployeeResponseDto
                {
                    Id = e.Id,
                    EmployeeCode = e.EmployeeCode,
                    FullName = e.FullName ?? string.Empty,
                    Email = e.Email,
                    IsActive = e.IsActive,
                    PhoneNumber = e.PhoneNumber,
                    Department = e.Department,
                    Designation = e.Designation,
                    DateOfBirth = e.DateOfBirth,
                    JoinDate = e.JoinDate,
                    ShiftName = e.Shift != null ? e.Shift.Name : null,
                    Address = e.Address,
                    EmergencyContactNumber = e.EmergencyContactNumber,
                    EmergencyContactName = e.EmergencyContactName,
                    BloodGroup = e.BloodGroup
                })
                .ToListAsync();
        }

        public async Task<EmployeeResponseDto?> GetByIdAsync(int id)
        {
            return await _dbContext.Employees
                .AsNoTracking()
                .Where(e => e.Id == id)
                .Select(e => new EmployeeResponseDto
                {
                    Id = e.Id,
                    EmployeeCode = e.EmployeeCode,
                    FullName = e.FullName ?? string.Empty,
                    Email = e.Email,
                    IsActive = e.IsActive,
                    PhoneNumber = e.PhoneNumber,
                    Department = e.Department,
                    Designation = e.Designation,
                    DateOfBirth = e.DateOfBirth,
                    JoinDate = e.JoinDate,
                    ShiftName = e.Shift != null ? e.Shift.Name : null,
                    Address = e.Address,
                    EmergencyContactNumber = e.EmergencyContactNumber,
                    EmergencyContactName = e.EmergencyContactName,
                    BloodGroup = e.BloodGroup
                })
                .FirstOrDefaultAsync();
        }


        public async Task<RegisterEmployeeResponseDto> CreateAsync(
      CreateEmployeeDto dto)
        {
            var employeeCode = dto.EmployeeCode.Trim();

            bool employeeExists = await _dbContext.Employees
                .AnyAsync(e => e.EmployeeCode == employeeCode);

            if (employeeExists)
                throw new InvalidOperationException(
                    "Employee code already exists.");

            bool userExists = await _dbContext.Users
                .AnyAsync(u => u.Username == employeeCode);

            if (userExists)
                throw new InvalidOperationException(
                    "A login account already exists for this employee code.");

            bool shiftExists = await _dbContext.Shifts
                .AnyAsync(s => s.Id == dto.ShiftId);

            if (!shiftExists)
                throw new InvalidOperationException(
                    $"Shift ID {dto.ShiftId} does not exist. Select a valid shift.");

            var employee = new Employee
            {
                EmployeeCode = employeeCode,
                FullName = dto.FullName.Trim(),
                Email = dto.Email?.Trim(),
                Department = dto.Department?.Trim(),
                Designation = dto.Designation?.Trim(),
                //DateOfBirth = dto.DateOfBirth,
                JoinDate = dto.JoinDate,
                ShiftId = dto.ShiftId,
                IsActive = true
            };

            // Generate a temporary password based on employee code.
            // e.g. "emp14" → "Emp14@123"
            var temporaryPassword = GenerateTemporaryPassword(employeeCode);

            await using var transaction =
                await _dbContext.Database.BeginTransactionAsync();

            try
            {
                _dbContext.Employees.Add(employee);
                await _dbContext.SaveChangesAsync();

                var user = new User
                {
                    Username = employeeCode,
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword(
                        temporaryPassword),
                    Role = "Employee",
                    EmployeeId = employee.Id,
                    IsActive = true
                };

                _dbContext.Users.Add(user);
                await _dbContext.SaveChangesAsync();

                await transaction.CommitAsync();

                return new RegisterEmployeeResponseDto
                {
                    Id = employee.Id,
                    EmployeeCode = employee.EmployeeCode,
                    FullName = employee.FullName ?? string.Empty,
                    Email = employee.Email,
                    Username = user.Username,
                    TemporaryPassword = temporaryPassword
                };
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        private static string GenerateTemporaryPassword(string employeeCode)
        {
            // Format: first letter uppercase + rest of code + @123
            // e.g. "emp14" → "Emp14@123"
            var code = employeeCode.Trim();
            return $"{char.ToUpper(code[0])}{code[1..]}@123";
        }


        public async Task<bool> UpdateAsync(int id, UpdateEmployeeDto dto)
        {
            var employee = await _dbContext.Employees.FindAsync(id);

            if (employee is null)
                return false;

            employee.FullName = dto.FullName.Trim();
            employee.Email = dto.Email?.Trim();
            employee.IsActive = dto.IsActive;
            employee.Department = dto.Department?.Trim();
            employee.Designation = dto.Designation?.Trim();
            employee.PhoneNumber = dto.PhoneNumber?.Trim();
            employee.ShiftId = dto.ShiftId;
            employee.Address = dto.Address;
            employee.BloodGroup = dto.BloodGroup;
            employee.EmergencyContactName = dto.EmergencyContactName;
            employee.EmergencyContactNumber = dto.EmergencyContactNumber;

            if (dto.DateOfBirth.HasValue)
                employee.DateOfBirth = dto.DateOfBirth.Value;

            if (dto.JoinDate.HasValue)
                employee.JoinDate = dto.JoinDate.Value;

            await _dbContext.SaveChangesAsync();
            return true;
        }
    }
}
