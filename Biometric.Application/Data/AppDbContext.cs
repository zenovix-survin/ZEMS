using BiometricSystem.Biometric.Domain.Entities;
using BiometricSystem.Biometric.Domain.Enums;
using Microsoft.EntityFrameworkCore;

namespace BiometricSystem.Biometric.Application.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    { }

    public DbSet<Employee> Employees { get; set; }
    public DbSet<Device> Devices { get; set; }
    public DbSet<EmployeeDeviceMap> EmployeeDeviceMappings { get; set; }
    public DbSet<PunchRecords> PunchRecord { get; set; }
    public DbSet<Shift> Shifts { get; set; }
    public DbSet<Holiday> Holidays { get; set; }
    public DbSet<LeaveRequest> LeaveRequests { get; set; }
    public DbSet<LeaveBalance> LeaveBalances { get; set; } = null!;
    public DbSet<DailyAttendance> DailyAttendances { get; set; }
    public DbSet<User> Users { get; set; }
    public DbSet<DocumentType> DocumentTypes { get; set; } = null!;
    public DbSet<EmployeeDocument> EmployeeDocuments { get; set; } = null!;
    public DbSet<AttendanceCorrectionRequest> AttendanceCorrectionRequests { get; set; } = null!;
    public DbSet<TypingPassage> TypingPassages { get; set; } = null!;
    public DbSet<TypingTestSession> TypingTestSessions { get; set; } = null!;
    public DbSet<TypingAttempt> TypingAttempts { get; set; } = null!;
    public DbSet<EmployeeTypingProgress> EmployeeTypingProgresses { get; set; } = null!;
    public DbSet<CelebrationPost> CelebrationPosts { get; set; } = null!;
    public DbSet<CelebrationPostEmployee> CelebrationPostEmployees { get; set; } = null!;
    public DbSet<Feedback> EmployeeFeedbacks { get; set; }
    public DbSet<LeaveAccrual> leaveAccruals { get; set; }
    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<Employee>()
            .HasIndex(e => e.EmployeeCode)
            .IsUnique();

        modelBuilder.Entity<Employee>()
            .Property(e => e.EmployeeCode)
            .HasMaxLength(50)
            .IsRequired();

        modelBuilder.Entity<Employee>()
            .Property(e => e.FullName)
            .HasMaxLength(150)
            .IsRequired();

        modelBuilder.Entity<EmployeeDeviceMap>()
            .HasIndex(m => new { m.DeviceId, m.DeviceUserId })
            .IsUnique();

        modelBuilder.Entity<DailyAttendance>()
            .HasIndex(a => new { a.EmployeeId, a.Date })
            .IsUnique();

        modelBuilder.Entity<PunchRecords>()
            .HasIndex(p => new { p.EmployeeId, p.PunchTime });

        modelBuilder.Entity<PunchRecords>()
            .HasOne<Employee>()
            .WithMany()
            .HasForeignKey(p => p.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<PunchRecords>()
            .HasOne<Device>()
            .WithMany()
            .HasForeignKey(p => p.DeviceId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<LeaveBalance>()
            .HasOne(lb => lb.Employee)
            .WithMany()
            .HasForeignKey(lb => lb.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<LeaveBalance>()
            .HasIndex(lb => new { lb.EmployeeId, lb.LeaveType, lb.Year })
            .IsUnique();

        modelBuilder.Entity<LeaveRequest>()
            .HasOne(lr => lr.Employee)
            .WithMany()
            .HasForeignKey(lr => lr.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<LeaveRequest>()
            .HasIndex(lr => new { lr.EmployeeId, lr.FromDate, lr.ToDate });

        modelBuilder.Entity<Holiday>()
            .HasIndex(h => h.Date)
            .IsUnique();

        // AttendanceCorrectionRequest configuration
        modelBuilder.Entity<AttendanceCorrectionRequest>()
            .HasOne(r => r.Employee)
            .WithMany()
            .HasForeignKey(r => r.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<AttendanceCorrectionRequest>()
            .HasIndex(r => new { r.EmployeeId, r.Date })
            .IsUnique();

        // Typing Module configuration
        modelBuilder.Entity<TypingTestSession>()
            .HasOne(s => s.Employee)
            .WithMany()
            .HasForeignKey(s => s.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<TypingTestSession>()
            .HasOne(s => s.Passage)
            .WithMany()
            .HasForeignKey(s => s.PassageId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<TypingAttempt>()
            .HasOne(a => a.Employee)
            .WithMany()
            .HasForeignKey(a => a.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<TypingAttempt>()
            .HasOne(a => a.Passage)
            .WithMany()
            .HasForeignKey(a => a.PassageId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<EmployeeTypingProgress>()
            .HasOne(p => p.Employee)
            .WithMany()
            .HasForeignKey(p => p.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<EmployeeTypingProgress>()
            .HasIndex(p => p.EmployeeId)
            .IsUnique();

        // Celebration & Recognition configuration
        modelBuilder.Entity<CelebrationPost>()
            .HasOne(p => p.PostedByEmployee)
            .WithMany()
            .HasForeignKey(p => p.PostedByEmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CelebrationPostEmployee>()
            .HasOne(cpe => cpe.CelebrationPost)
            .WithMany(p => p.RecognizedEmployees)
            .HasForeignKey(cpe => cpe.CelebrationPostId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<CelebrationPostEmployee>()
            .HasOne(cpe => cpe.Employee)
            .WithMany()
            .HasForeignKey(cpe => cpe.EmployeeId)
            .OnDelete(DeleteBehavior.Restrict);

        modelBuilder.Entity<CelebrationPostEmployee>()
            .HasIndex(cpe => new { cpe.CelebrationPostId, cpe.EmployeeId })
            .IsUnique();

        //feedbaack
        modelBuilder.Entity<Feedback>()
      .HasOne(f => f.Employee)
      .WithMany()
      .HasForeignKey(f => f.EmployeeId)
      .OnDelete(DeleteBehavior.SetNull);

        modelBuilder.Entity<Feedback>()
            .HasIndex(f => f.SubmittedAtUtc);

        modelBuilder.Entity<LeaveAccrual>()
     .HasIndex(x => new
     {
        x.EmployeeId,
        x.Year,
        x.Month,
        x.LeaveType
     })
     .IsUnique();
    }
}
