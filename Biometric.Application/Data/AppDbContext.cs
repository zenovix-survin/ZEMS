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
    public DbSet<ComputerDevice> ComputerDevices { get; set; }
    public DbSet<EmployeeComputerMapping> EmployeeComputerMappings { get; set; }
    public DbSet<EmployeeScreenshot> EmployeeScreenshots { get; set; }
    public DbSet<EmployeeActivityLog> EmployeeActivityLogs { get; set; }
    public DbSet<ProductivityRule> ProductivityRules { get; set; }
    public DbSet<PendingComputerEnrollment> PendingComputerEnrollments { get; set; }
    public DbSet<MonitoringConfig> MonitoringConfigs { get; set; }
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



        // Employee Computer Monitoring Configuration

        modelBuilder.Entity<ComputerDevice>(entity =>
        {
            entity.Property(c => c.MachineName)
                .HasMaxLength(255)
                .IsRequired();

            entity.Property(c => c.MacAddress)
                .HasMaxLength(17)
                .IsRequired();

            entity.Property(c => c.OperatingSystem)
                .HasMaxLength(256);

            entity.HasIndex(c => c.MachineName);

            entity.HasIndex(c => c.MacAddress);

            entity.Property(c => c.EnrollmentTokenHash)
       .HasMaxLength(500);

            entity.Property(c => c.DeviceAccessTokenHash)
                .HasMaxLength(500);

            entity.Property(c => c.ClientAgentVersion)
                .HasMaxLength(100);
        });

        modelBuilder.Entity<EmployeeComputerMapping>(entity =>
        {
            entity.Property(m => m.WindowsUserName)
                .HasMaxLength(256)
                .IsRequired();

            entity.HasOne(m => m.Employee)
                .WithMany(e => e.ComputerMappings)
                .HasForeignKey(m => m.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(m => m.ComputerDevice)
                .WithMany(c => c.EmployeeMappings)
                .HasForeignKey(m => m.ComputerDeviceId)
                .OnDelete(DeleteBehavior.Restrict);

            // A computer can have only one active employee assignment.
            // Historical assignments remain available.
            entity.HasIndex(m => m.ComputerDeviceId)
                .IsUnique()
                .HasFilter("[IsActive] = 1");

            entity.HasIndex(m => m.EmployeeId);
        });

        modelBuilder.Entity<EmployeeScreenshot>(entity =>
        {
            entity.Property(s => s.StorageKey)
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(s => s.ContentType)
                .HasMaxLength(100)
                .IsRequired();

            entity.HasOne(s => s.Employee)
                .WithMany()
                .HasForeignKey(s => s.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(s => s.ComputerDevice)
                .WithMany()
                .HasForeignKey(s => s.ComputerDeviceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(s => new { s.EmployeeId, s.CapturedAtUtc });

            entity.HasIndex(s => new { s.ComputerDeviceId, s.CapturedAtUtc });
        });

        // Employee Activity Log Configuration

        modelBuilder.Entity<EmployeeActivityLog>(entity =>
        {
            entity.HasKey(x => x.Id);

            entity.Property(x => x.ClientEventId)
                .IsRequired();

            entity.Property(x => x.ActivityType)
                .HasMaxLength(50)
                .IsRequired();

            entity.Property(x => x.ApplicationName)
                .HasMaxLength(255);

            entity.Property(x => x.WindowTitle)
                .HasMaxLength(1000);

            entity.Property(x => x.WebsiteUrl)
                .HasMaxLength(2048);

            entity.Property(x => x.ProductivityCategory)
                .HasMaxLength(30)
                .IsRequired();

            entity.HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasOne(x => x.ComputerDevice)
                .WithMany()
                .HasForeignKey(x => x.ComputerDeviceId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => new
            {
                x.ComputerDeviceId,
                x.ClientEventId
            })
            .IsUnique();

            entity.HasIndex(x => new
            {
                x.EmployeeId,
                x.StartedAtUtc
            });

            entity.HasIndex(x => new
            {
                x.ComputerDeviceId,
                x.StartedAtUtc
            });
        });


        // Productivity Rule Configuration

        modelBuilder.Entity<ProductivityRule>(entity =>
        {
            entity.Property(r => r.RuleType)
                .HasMaxLength(30)
                .IsRequired();

            entity.Property(r => r.MatchValue)
                .HasMaxLength(500)
                .IsRequired();

            entity.Property(r => r.Classification)
                .HasMaxLength(30)
                .IsRequired();

            entity.HasIndex(r => new
            {
                r.RuleType,
                r.MatchValue
            });
        });

        //
        modelBuilder.Entity<PendingComputerEnrollment>(entity =>
        {
            entity.Property(x => x.WindowsUserName)
                .HasMaxLength(256)
                .IsRequired();

            entity.Property(x => x.EnrollmentTokenHash)
                .HasMaxLength(500)
                .IsRequired();

            entity.HasOne(x => x.Employee)
                .WithMany()
                .HasForeignKey(x => x.EmployeeId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.HasIndex(x => x.EmployeeId);

            entity.HasIndex(x => x.ExpiresAtUtc);
        });

        // MonitoringConfig — per-device or global default (ComputerDeviceId == null)
        modelBuilder.Entity<MonitoringConfig>(entity =>
        {
            entity.HasOne(c => c.ComputerDevice)
                .WithMany()
                .HasForeignKey(c => c.ComputerDeviceId)
                .OnDelete(DeleteBehavior.Cascade)
                .IsRequired(false);

            // Only one config row per device (or one global row where DeviceId is null).
            entity.HasIndex(c => c.ComputerDeviceId)
                .IsUnique()
                .HasFilter(null);
        });
    }
}
