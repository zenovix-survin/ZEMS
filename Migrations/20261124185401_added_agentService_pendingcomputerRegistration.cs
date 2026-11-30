using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BiometricSystem.Migrations
{
    /// <inheritdoc />
    public partial class added_agentService_pendingcomputerRegistration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "EnrollmentTokenExpiresAtUtc",
                table: "ComputerDevices",
                type: "datetime2",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "PendingComputerEnrollments",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    EmployeeId = table.Column<int>(type: "int", nullable: false),
                    WindowsUserName = table.Column<string>(type: "nvarchar(256)", maxLength: 256, nullable: false),
                    EnrollmentTokenHash = table.Column<string>(type: "nvarchar(500)", maxLength: 500, nullable: false),
                    CreatedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    ExpiresAtUtc = table.Column<DateTime>(type: "datetime2", nullable: false),
                    IsUsed = table.Column<bool>(type: "bit", nullable: false),
                    UsedAtUtc = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_PendingComputerEnrollments", x => x.Id);
                    table.ForeignKey(
                        name: "FK_PendingComputerEnrollments_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_PendingComputerEnrollments_EmployeeId",
                table: "PendingComputerEnrollments",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_PendingComputerEnrollments_ExpiresAtUtc",
                table: "PendingComputerEnrollments",
                column: "ExpiresAtUtc");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "PendingComputerEnrollments");

            migrationBuilder.DropColumn(
                name: "EnrollmentTokenExpiresAtUtc",
                table: "ComputerDevices");
        }
    }
}
