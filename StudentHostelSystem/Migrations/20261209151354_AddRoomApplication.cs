using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudentHostelSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddRoomApplication : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "RoomApplications",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    StudentId = table.Column<int>(type: "int", nullable: false),
                    RoomId = table.Column<string>(type: "nvarchar(10)", maxLength: 10, nullable: false),
                    StartDate = table.Column<DateOnly>(type: "date", nullable: false),
                    EndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    AppliedAt = table.Column<DateTime>(type: "datetime2", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RejectReason = table.Column<string>(type: "nvarchar(200)", maxLength: 200, nullable: true),
                    SignatureURL = table.Column<string>(type: "nvarchar(100)", maxLength: 100, nullable: true),
                    CheckInAt = table.Column<DateTime>(type: "datetime2", nullable: true),
                    CheckOutAt = table.Column<DateTime>(type: "datetime2", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoomApplications", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoomApplications_Rooms_RoomId",
                        column: x => x.RoomId,
                        principalTable: "Rooms",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RoomApplications_Users_StudentId",
                        column: x => x.StudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "RoomSwaps",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    RequesterId = table.Column<int>(type: "int", nullable: false),
                    TargetStudentId = table.Column<int>(type: "int", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_RoomSwaps", x => x.Id);
                    table.ForeignKey(
                        name: "FK_RoomSwaps_Users_RequesterId",
                        column: x => x.RequesterId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                    table.ForeignKey(
                        name: "FK_RoomSwaps_Users_TargetStudentId",
                        column: x => x.TargetStudentId,
                        principalTable: "Users",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Restrict);
                });

            migrationBuilder.CreateTable(
                name: "ContractRenewals",
                columns: table => new
                {
                    Id = table.Column<int>(type: "int", nullable: false)
                        .Annotation("SqlServer:Identity", "1, 1"),
                    ApplicationId = table.Column<int>(type: "int", nullable: false),
                    NewEndDate = table.Column<DateOnly>(type: "date", nullable: false),
                    Status = table.Column<string>(type: "nvarchar(20)", maxLength: 20, nullable: false),
                    RequestedAt = table.Column<DateTime>(type: "datetime2", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_ContractRenewals", x => x.Id);
                    table.ForeignKey(
                        name: "FK_ContractRenewals_RoomApplications_ApplicationId",
                        column: x => x.ApplicationId,
                        principalTable: "RoomApplications",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_ContractRenewals_ApplicationId",
                table: "ContractRenewals",
                column: "ApplicationId");

            migrationBuilder.CreateIndex(
                name: "IX_RoomApplications_RoomId",
                table: "RoomApplications",
                column: "RoomId");

            migrationBuilder.CreateIndex(
                name: "IX_RoomApplications_StudentId",
                table: "RoomApplications",
                column: "StudentId");

            migrationBuilder.CreateIndex(
                name: "IX_RoomSwaps_RequesterId",
                table: "RoomSwaps",
                column: "RequesterId");

            migrationBuilder.CreateIndex(
                name: "IX_RoomSwaps_TargetStudentId",
                table: "RoomSwaps",
                column: "TargetStudentId");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "ContractRenewals");

            migrationBuilder.DropTable(
                name: "RoomSwaps");

            migrationBuilder.DropTable(
                name: "RoomApplications");
        }
    }
}
