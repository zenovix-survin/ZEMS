using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.DTOs;
using BiometricSystem.Biometric.Domain.Entities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Route("api/[controller]")]
    [ApiController]
    public class AuthController : ControllerBase
    {
        private readonly AppDbContext _db;
        private readonly IConfiguration _config;

        public AuthController(AppDbContext db, IConfiguration config)
        {
            _db = db;
            _config = config;
        }



        // 2. Single Login Endpoint for Both Admins and Employees
        [EnableRateLimiting("LoginPolicy")]
        [AllowAnonymous]
        [HttpPost("login")]
        public async Task<IActionResult> Login([FromBody] LoginDto dto)
        {
            var user = await _db.Users
                .Include(u => u.Employee)
                .FirstOrDefaultAsync(u => u.Username == dto.Username.Trim() && u.IsActive);

            if (user == null || !BCrypt.Net.BCrypt.Verify(dto.Password, user.PasswordHash))
            {
                return Unauthorized(new { message = "Invalid username or password." });
            }

            var token = GenerateJwtToken(user, out var expiresAt);

            return Ok(new AuthResponseDto
            {
                Token = token,
                Username = user.Username,
                Role = user.Role,
                EmployeeId = user.EmployeeId,
                ExpiresAt = expiresAt
            });
        }

        // 3. Admin creates login credentials for an existing Employee
        [Authorize(Roles = "Admin")]
        [HttpPost("register")]
        public async Task<IActionResult> RegisterEmployee([FromBody] RegisterUserDto dto)
        {
            var employee = await _db.Employees
                .FirstOrDefaultAsync(e => e.Id == dto.EmployeeId && e.IsActive);

            if (employee == null)
            {
                return NotFound(new { message = $"Active employee with ID {dto.EmployeeId} not found." });
            }

            var username = employee.EmployeeCode.Trim();

            var exists = await _db.Users.AnyAsync(u => u.Username == username);
            if (exists)
            {
                return Conflict(new { message = $"User account for employee code '{username}' already exists." });
            }

            var user = new User
            {
                Username = username,
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
                Role = "Employee",
                EmployeeId = dto.EmployeeId,
                IsActive = true
            };

            _db.Users.Add(user);
            await _db.SaveChangesAsync();

            return Ok(new
            {
                message = "Employee account created successfully.",
                username = user.Username,
                employeeId = user.EmployeeId
            });
        }

        // 4. (Optional) Existing Admin creates another Admin
        [Authorize(Roles = "Admin")]
        [HttpPost("create-admin")]
        public async Task<IActionResult> CreateAdmin([FromBody] CreateAdminDto dto)
        {
            var exists = await _db.Users.AnyAsync(u => u.Username == dto.Username.Trim());
            if (exists)
            {
                return Conflict(new { message = "Username already exists." });
            }

            var admin = new User
            {
                Username = dto.Username.Trim(),
                PasswordHash = BCrypt.Net.BCrypt.HashPassword(dto.Password),
                Role = "Admin",
                EmployeeId = null,
                IsActive = true
            };

            _db.Users.Add(admin);
            await _db.SaveChangesAsync();

            return Ok(new { message = "New Admin created successfully.", username = admin.Username });
        }

        private string GenerateJwtToken(User user, out DateTime expiresAt)
        {
            var keyString = _config["Jwt:Key"]
                ?? throw new InvalidOperationException(
                    "JWT signing key is not configured.");

            var issuer = _config["Jwt:Issuer"]
                ?? throw new InvalidOperationException(
                    "JWT issuer is not configured.");

            var audience = _config["Jwt:Audience"]
                ?? throw new InvalidOperationException(
                    "JWT audience is not configured.");

            var expiryDays = int.TryParse(
                _config["Jwt:ExpiryDays"],
                out var days) && days > 0
                    ? days
                    : 7;

            var keyBytes = Encoding.UTF8.GetBytes(keyString);

            if (keyBytes.Length < 32)
            {
                throw new InvalidOperationException(
                    "JWT signing key must be at least 32 bytes long.");
            }

            var key = new SymmetricSecurityKey(keyBytes);

            var creds = new SigningCredentials(
                key,
                SecurityAlgorithms.HmacSha256);

            expiresAt = DateTime.UtcNow.AddDays(expiryDays);

            var claims = new List<Claim>
    {
        new Claim(ClaimTypes.NameIdentifier, user.Id.ToString()),
        new Claim(ClaimTypes.Name, user.Username),
        new Claim(ClaimTypes.Role, user.Role),
        new Claim("employee_id", user.EmployeeId?.ToString() ?? "0")
    };

            var token = new JwtSecurityToken(
                issuer: issuer,
                audience: audience,
                claims: claims,
                expires: expiresAt,
                signingCredentials: creds
            );

            return new JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}