using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BiometricSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddActivityEventIdAndCompletedIntervals : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "ClientEventId",
                table: "EmployeeActivityLogs",
                type: "uniqueidentifier",
                nullable: false,
                defaultValue: new Guid("00000000-0000-0000-0000-000000000000"));

            migrationBuilder.CreateIndex(
                name: "IX_EmployeeActivityLogs_ComputerDeviceId_ClientEventId",
                table: "EmployeeActivityLogs",
                columns: new[] { "ComputerDeviceId", "ClientEventId" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_EmployeeActivityLogs_ComputerDeviceId_ClientEventId",
                table: "EmployeeActivityLogs");

            migrationBuilder.DropColumn(
                name: "ClientEventId",
                table: "EmployeeActivityLogs");
        }
    }
}
