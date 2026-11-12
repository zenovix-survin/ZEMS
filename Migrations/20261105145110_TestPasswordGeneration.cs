using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BiometricSystem.Migrations
{
    /// <inheritdoc />
    public partial class TestPasswordGeneration : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "FinalTestPassword",
                table: "EmployeeTypingProgresses",
                type: "nvarchar(max)",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "FinalTestPasswordExpiryUtc",
                table: "EmployeeTypingProgresses",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<bool>(
                name: "FinalTestPasswordUsed",
                table: "EmployeeTypingProgresses",
                type: "bit",
                nullable: false,
                defaultValue: false);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "FinalTestPassword",
                table: "EmployeeTypingProgresses");

            migrationBuilder.DropColumn(
                name: "FinalTestPasswordExpiryUtc",
                table: "EmployeeTypingProgresses");

            migrationBuilder.DropColumn(
                name: "FinalTestPasswordUsed",
                table: "EmployeeTypingProgresses");
        }
    }
}
