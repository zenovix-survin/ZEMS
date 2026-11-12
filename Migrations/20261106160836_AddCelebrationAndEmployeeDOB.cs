using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace BiometricSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddCelebrationAndEmployeeDOB : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateOnly>(
                name: "DateOfBirth",
                table: "Employees",
                type: "date",
                nullable: true);

            migrationBuilder.CreateTable(
                name: "CelebrationPosts",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    Type = table.Column<int>(type: "int", nullable: false),
                    Title = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    Message = table.Column<string>(type: "nvarchar(max)", nullable: false),
                    PostedByEmployeeId = table.Column<int>(type: "int", nullable: true),
                    PostedByName = table.Column<string>(type: "nvarchar(max)", nullable: true),
                    PostDate = table.Column<DateOnly>(type: "date", nullable: false),
                    CreatedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CelebrationPosts", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CelebrationPosts_Employees_PostedByEmployeeId",
                        column: x => x.PostedByEmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "CelebrationPostEmployees",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    CelebrationPostId = table.Column<int>(type: "int", nullable: false),
                    EmployeeId = table.Column<int>(type: "int", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_CelebrationPostEmployees", x => x.Id);
                    table.ForeignKey(
                        name: "FK_CelebrationPostEmployees_CelebrationPosts_CelebrationPostId",
                        column: x => x.CelebrationPostId,
                        principalTable: "CelebrationPosts",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                    table.ForeignKey(
                        name: "FK_CelebrationPostEmployees_Employees_EmployeeId",
                        column: x => x.EmployeeId,
                        principalTable: "Employees",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateIndex(
                name: "IX_CelebrationPostEmployees_CelebrationPostId_EmployeeId",
                table: "CelebrationPostEmployees",
                columns: new[] { "CelebrationPostId", "EmployeeId" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_CelebrationPostEmployees_EmployeeId",
                table: "CelebrationPostEmployees",
                column: "EmployeeId");

            migrationBuilder.CreateIndex(
                name: "IX_CelebrationPosts_PostedByEmployeeId",
                table: "CelebrationPosts",
                column: "PostedByEmployeeId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "CelebrationPostEmployees");

            migrationBuilder.DropTable(
                name: "CelebrationPosts");

            migrationBuilder.DropColumn(
                name: "DateOfBirth",
                table: "Employees");
        }
    }
}
