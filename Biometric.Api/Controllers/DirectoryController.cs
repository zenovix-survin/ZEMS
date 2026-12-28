using BiometricSystem.Biometric.Application.Data;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Api.Controllers
{
    [Authorize(Roles = "Admin,Employee")]
    [Route("api/[controller]")]
    [ApiController]
    public class DirectoryController : ControllerBase
    {
        private readonly AppDbContext _context;

        public DirectoryController(AppDbContext context)
        {
            _context = context;
        }


        [HttpGet]
        public async Task<IActionResult> GetDirectory([FromQuery] string? search, [FromQuery] string? department)
        {
            var query = _context.Employees.AsNoTracking().Where(e => e.IsActive);
            if (!string.IsNullOrWhiteSpace(search))
            {
                var s = search.Trim().ToLower();
                query = query.Where(e => e.FullName.ToLower().Contains(s) ||
                                         (e.Email != null && e.Email.ToLower().Contains(s)));
            }
            if (!string.IsNullOrWhiteSpace(department))
            {
                query = query.Where(e => e.Department == department);
            }
            var directory = await query
                .OrderBy(e => e.FullName)
                .Select(e => new
                {
                    e.Id,
                    e.FullName,
                    e.Email,
                    e.PhoneNumber,
                    e.Department,
                    e.Designation,
                    e.Shift.Name
                })
                .ToListAsync();
            return Ok(directory);
        }
    }
}
