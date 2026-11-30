using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BiometricSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddMonitoringConfig : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "MonitoringConfigs",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ComputerDeviceId = table.Column<int>(type: "int", nullable: true),
                    ScreenshotIntervalSeconds = table.Column<int>(type: "int", nullable: false),
                    ScreenshotJpegQuality = table.Column<int>(type: "int", nullable: false),
                    ActivityPollIntervalSeconds = table.Column<int>(type: "int", nullable: false),
                    MinIntervalDurationSeconds = table.Column<int>(type: "int", nullable: false),
                    IdleThresholdSeconds = table.Column<int>(type: "int", nullable: false),
                    ActivityUploadIntervalSeconds = table.Column<int>(type: "int", nullable: false),
                    ActivityUploadBatchSize = table.Column<int>(type: "int", nullable: false),
                    ShowTrayIcon = table.Column<bool>(type: "bit", nullable: false),
                    ShowStartupNotification = table.Column<bool>(type: "bit", nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    UpdatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_MonitoringConfigs", x => x.Id);
                    table.ForeignKey(
                        name: "FK_MonitoringConfigs_ComputerDevices_ComputerDeviceId",
                        column: x => x.ComputerDeviceId,
                        principalTable: "ComputerDevices",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_MonitoringConfigs_ComputerDeviceId",
                table: "MonitoringConfigs",
                column: "ComputerDeviceId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "MonitoringConfigs");
        }
    }
}
