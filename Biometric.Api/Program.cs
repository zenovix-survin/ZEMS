using BiometricSystem.Biometric.Api.Configuration;
using BiometricSystem.Biometric.Api.Hubs;
using BiometricSystem.Biometric.Api.Services;
using BiometricSystem.Biometric.Application.Data;
using BiometricSystem.Biometric.Application.Interfaces;
using BiometricSystem.Biometric.Application.Services;
using BiometricSystem.Biometric.Infrastructure.Services;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Scalar.AspNetCore;
using System.Text;
using System.Threading.RateLimiting;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddControllers();

builder.Services.AddCors(options =>
{
    options.AddPolicy("ReactFrontend", policy =>
    {
        policy
            .WithOrigins(
                "http://localhost:5173",
                "https://localhost:5173"
            )
            .AllowAnyHeader()
            .AllowAnyMethod()
            .AllowCredentials();
    });
});

// signal R

builder.Services.AddSignalR(options =>
{
    options.EnableDetailedErrors = false;

    options.MaximumReceiveMessageSize =
        32 * 1024;

    options.KeepAliveInterval =
        TimeSpan.FromSeconds(15);

    options.ClientTimeoutInterval =
        TimeSpan.FromSeconds(30);

    options.MaximumParallelInvocationsPerClient = 1;
});

// Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
builder.Services.AddOpenApi();

builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseSqlServer(
        builder.Configuration.GetConnectionString("DefaultConnection")));

// JWT Authentication Configuration
var jwtKey = builder.Configuration["Jwt:Key"]
    ?? throw new InvalidOperationException(
        "JWT signing key is not configured.");

var jwtKeyBytes = Encoding.UTF8.GetBytes(jwtKey);

if (jwtKeyBytes.Length < 32)
{
    throw new InvalidOperationException(
        "JWT signing key must be at least 32 bytes long.");
}

var jwtIssuer = builder.Configuration["Jwt:Issuer"]
    ?? throw new InvalidOperationException("JWT issuer is not configured.");

var jwtAudience = builder.Configuration["Jwt:Audience"]
    ?? throw new InvalidOperationException("JWT audience is not configured.");

builder.Services.AddAuthentication(options =>
{
    options.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
    options.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
})
.AddJwtBearer(options =>
{
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidateIssuer = true,
        ValidateAudience = true,
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        ValidIssuer = jwtIssuer,
        ValidAudience = jwtAudience,
        IssuerSigningKey = new SymmetricSecurityKey(jwtKeyBytes)
    };

    options.Events = new JwtBearerEvents
    {
        OnMessageReceived = context =>
        {
            var accessToken =
                context.Request.Query["access_token"];

            var path =
                context.HttpContext.Request.Path;

            if (!string.IsNullOrEmpty(accessToken) &&
                path.StartsWithSegments("/hubs/live-screen"))
            {
                context.Token = accessToken;
            }

            return Task.CompletedTask;
        }
    };
});

builder.Services.AddAuthorization();

builder.Services.AddScoped<IEmployeeService, EmployeeService>();
builder.Services.AddScoped<IPunchService, PunchService>();
builder.Services.AddScoped<IAttendanceProcessor, AttendanceProcessorService>();
builder.Services.AddScoped<IShiftService, ShiftService>();
builder.Services.AddScoped<ILeaveService, LeaveService>();
builder.Services.AddScoped<IHolidayService, HolidayService>();
builder.Services.AddScoped<IDocumentService, DocumentService>();
builder.Services.AddScoped<ITypingService, TypingService>();
builder.Services.AddScoped<ICelebrationService, CelebrationService>();
builder.Services.AddScoped<IFeedbackService, FeedbackService>();
builder.Services.AddScoped<ProductivityAnalyticsService>();
builder.Services.AddScoped<ProductivityRuleService>();
builder.Services.AddScoped<IMonitoringService, MonitoringService>();

// Background Worker to automatically process daily attendance after shifts end
builder.Services.AddHostedService<BiometricSystem.Biometric.Worker.DailyAttendanceWorker>();
builder.Services.AddHostedService<MonitoringDataRetentionService>();

builder.Services.Configure<LiveScreenOptions>(
    builder.Configuration.GetSection("LiveScreen"));

builder.Services.AddSingleton<LiveScreenSessionRegistry>();
builder.Services.AddSingleton<LiveScreenReadiness>();
builder.Services.AddHostedService<LiveScreenMediaSupervisor>();
builder.Services.AddSingleton<DeviceConnectionRegistry>();
builder.Services.AddSingleton<MediaAuthorizationService>();

builder.Services.AddScoped<LiveScreenAvailabilityService>();
builder.Services.AddScoped<DeviceAuthenticationService>();

builder.Services.AddHostedService<LiveScreenSessionCleanupService>();


builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode =
        StatusCodes.Status429TooManyRequests;

    options.AddPolicy("LoginPolicy", context =>
    {
        var clientIp =
            context.Connection.RemoteIpAddress?.ToString()
            ?? "unknown";

        return RateLimitPartition.GetFixedWindowLimiter(
            clientIp,
            _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 30,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0,
                AutoReplenishment = true
            });
    });
});

var app = builder.Build();


// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.MapScalarApiReference();
}

app.UseHttpsRedirection();
app.UseCors("ReactFrontend");

app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

app.MapControllers();

app.MapHub<LiveScreenHub>("/hubs/live-screen",
    options =>
    {
        options.CloseOnAuthenticationExpiration = true;
    })
    .RequireAuthorization();

app.MapHub<DeviceConnectionHub>("/hubs/device-connection");

app.Run();
