using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudentHostelSystem.Migrations
{
    /// <inheritdoc />
    public partial class AddApplicationDetails : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "RejectReason",
                table: "RoomSwaps",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RequesterRoomId",
                table: "RoomSwaps",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<string>(
                name: "TargetRoomId",
                table: "RoomSwaps",
                type: "nvarchar(10)",
                maxLength: 10,
                nullable: false,
                defaultValue: "");

            migrationBuilder.AddColumn<DateTime>(
                name: "ApprovedAt",
                table: "RoomApplications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<DateTime>(
                name: "SignedAt",
                table: "RoomApplications",
                type: "datetime2",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "RejectReason",
                table: "ContractRenewals",
                type: "nvarchar(200)",
                maxLength: 200,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "RejectReason",
                table: "RoomSwaps");

            migrationBuilder.DropColumn(
                name: "RequesterRoomId",
                table: "RoomSwaps");

            migrationBuilder.DropColumn(
                name: "TargetRoomId",
                table: "RoomSwaps");

            migrationBuilder.DropColumn(
                name: "ApprovedAt",
                table: "RoomApplications");

            migrationBuilder.DropColumn(
                name: "SignedAt",
                table: "RoomApplications");

            migrationBuilder.DropColumn(
                name: "RejectReason",
                table: "ContractRenewals");
        }
    }
}
