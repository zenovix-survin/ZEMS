using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BiometricSystem.Migrations
{
    /// <inheritdoc />
    public partial class added_agentService : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "ComputerDevices",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    MachineName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: false),
                    MacAddress = table.Column<string>(type: "nvarchar(17)", maxLength: 17, nullable: false),
                    OperatingSystem = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    LastHeartbeatUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    RegisteredAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EnrollmentTokenHash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DeviceAccessTokenHash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: true),
                    DeviceAccessTokenExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    LastClientHeartbeatUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    ClientAgentVersion = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ComputerDevices", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "ProductivityRules",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RuleType = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    MatchValue = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    Classification = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    Priority = table.Column<int>(type: "int", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ProductivityRules", x => x.Id);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeActivityLogs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    ComputerDeviceId = table.Column<int>(type: "int", nullable: false),
                    ActivityType = table.Column<string>(type: "nvarchar(50)", maxLength: 50, nullable: false),
                    ApplicationName = table.Column<string>(type: "nvarchar(255)", maxLength: 255, nullable: true),
                    WindowTitle = table.Column<string>(type: "nvarchar(1000)", maxLength: 1000, nullable: true),
                    WebsiteUrl = table.Column<string>(type: "nvarchar(2048)", maxLength: 2048, nullable: true),
                    StartedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    EndedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true),
                    DurationSeconds = table.Column<int>(type: "int", nullable: false),
                    ProductivityCategory = table.Column<string>(type: "nvarchar(30)", maxLength: 30, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeActivityLogs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeActivityLogs_ComputerDevices_ComputerDeviceId",
                        column: x => x.ComputerDeviceId,
                        principalTable: "ComputerDevices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeActivityLogs_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeComputerMappings",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    ComputerDeviceId = table.Column<int>(type: "int", nullable: false),
                    WindowsUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    IsActive = table.Column<bool>(type: "bit", nullable: false),
                    AssignedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UnassignedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeComputerMappings", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeComputerMappings_ComputerDevices_ComputerDeviceId",
                        column: x => x.ComputerDeviceId,
                        principalTable: "ComputerDevices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeComputerMappings_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "EmployeeScreenshots",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    ComputerDeviceId = table.Column<int>(type: "int", nullable: false),
                    CapturedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    StorageKey = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    ContentType = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: false),
                    FileSizeBytes = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_EmployeeScreenshots", x => x.Id);
                    table.ForeignKey(
                        name: "FK_EmployeeScreenshots_ComputerDevices_ComputerDeviceId",
                        column: x => x.ComputerDeviceId,
                        principalTable: "ComputerDevices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_EmployeeScreenshots_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ComputerDevices_MacAddress",
                table: "ComputerDevices",
                column: "MacAddress");

            migrationBuilder.CreateIndex(
                name: "IX_ComputerDevices_MachineName",
                table: "ComputerDevices",
                column: "MachineName");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeActivityLogs_ComputerDeviceId_StartedAtUtc",
                table: "EmployeeActivityLogs",
                columns: new[] { "ComputerDeviceId", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeActivityLogs_EmployeeId_StartedAtUtc",
                table: "EmployeeActivityLogs",
                columns: new[] { "EmployeeId", "StartedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeComputerMappings_ComputerDeviceId",
                table: "EmployeeComputerMappings",
                column: "ComputerDeviceId",
                unique: true,
                filter: "[IsActive] = 1");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeComputerMappings_EmployeeId",
                table: "EmployeeComputerMappings",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeScreenshots_ComputerDeviceId_CapturedAtUtc",
                table: "EmployeeScreenshots",
                columns: new[] { "ComputerDeviceId", "CapturedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeScreenshots_EmployeeId_CapturedAtUtc",
                table: "EmployeeScreenshots",
                columns: new[] { "EmployeeId", "CapturedAtUtc" });

            migrationBuilder.CreateIndex(
                name: "IX_ProductivityRules_RuleType_MatchValue",
                table: "ProductivityRules",
                columns: new[] { "RuleType", "MatchValue" });
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "EmployeeActivityLogs");

            migrationBuilder.DropTable(
                name: "EmployeeComputerMappings");

            migrationBuilder.DropTable(
                name: "EmployeeScreenshots");

            migrationBuilder.DropTable(
                name: "ProductivityRules");

            migrationBuilder.DropTable(
                name: "ComputerDevices");
        }
    }
}
