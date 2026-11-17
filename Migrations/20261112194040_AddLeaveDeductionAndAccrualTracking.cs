using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BiometricSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddLeaveDeductionAndAccrualTracking : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<decimal>(
                name: "DeductedDays",
                table: "DailyAttendances",
                type: "decimal(18,2)",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "DeductedLeaveType",
                table: "DailyAttendances",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "leaveAccruals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    Year = table.Column<int>(type: "int", nullable: false),
                    Month = table.Column<int>(type: "int", nullable: false),
                    LeaveType = table.Column<string>(
                        type: "nvarchar(450)", nullable: false),
                    CreditedDays = table.Column<decimal>(
                        type: "decimal(18,2)", nullable: false),
                    CreditedAtUtc = table.Column<DateTime>(
                        type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_leaveAccruals", x => x.Id);
                });

            migrationBuilder.CreateIndex(
                name: "IX_leaveAccruals_EmployeeId_Year_Month_LeaveType",
                table: "leaveAccruals",
                columns: new[] { "EmployeeId", "Year", "Month", "LeaveType" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "leaveAccruals");

            migrationBuilder.DropColumn(
                name: "DeductedDays",
                table: "DailyAttendances");

            migrationBuilder.DropColumn(
                name: "DeductedLeaveType",
                table: "DailyAttendances");
        }
    }
}
