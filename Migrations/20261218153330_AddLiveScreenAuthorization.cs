using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BiometricSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddLiveScreenAuthorization : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTime>(
                name: "LiveScreenAuthorizedAssignmentUtc",
                table: "EmployeeComputerMappings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "LiveScreenAuthorizedAtUtc",
                table: "EmployeeComputerMappings",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "LiveScreenPolicyVersion",
                table: "EmployeeComputerMappings",
                type: "int",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "LiveScreenAuthorizedAssignmentUtc",
                table: "EmployeeComputerMappings");

            migrationBuilder.DropColumn(
                name: "LiveScreenAuthorizedAtUtc",
                table: "EmployeeComputerMappings");

            migrationBuilder.DropColumn(
                name: "LiveScreenPolicyVersion",
                table: "EmployeeComputerMappings");
        }
    }
}
