using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace StudentHostelSystem.Migrations
{
    /// <inheritdoc />
    public partial class AnnouncementKeepAfterAdminDelete : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Announcements_Users_AdminId",
                table: "Announcements");

            migrationBuilder.AlterColumn<int>(
                name: "AdminId",
                table: "Announcements",
                type: "int",
                nullable: true,
                oldClrType: typeof(int),
                oldType: "int");

            migrationBuilder.AddForeignKey(
                name: "FK_Announcements_Users_AdminId",
                table: "Announcements",
                column: "AdminId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.SetNull);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropForeignKey(
                name: "FK_Announcements_Users_AdminId",
                table: "Announcements");

            migrationBuilder.AlterColumn<int>(
                name: "AdminId",
                table: "Announcements",
                type: "int",
                nullable: false,
                defaultValue: 0,
                oldClrType: typeof(int),
                oldType: "int",
                oldNullable: true);

            migrationBuilder.AddForeignKey(
                name: "FK_Announcements_Users_AdminId",
                table: "Announcements",
                column: "AdminId",
                principalTable: "Users",
                principalColumn: "Id",
                onDelete: ReferentialAction.Restrict);
        }
    }
}
