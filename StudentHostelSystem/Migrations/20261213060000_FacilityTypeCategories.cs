using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using StudentHostelSystem.Models;

#nullable disable

namespace StudentHostelSystem.Migrations
{
    // Data only (no table changes): move existing facilities to the 4 broad types.
    // PIC: Desmond Ong Li Heng
    [DbContext(typeof(DB))]
    [Migration("20261213060000_FacilityTypeCategories")]
    public partial class FacilityTypeCategories : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Facilities SET Type = 'Laundry Machine' WHERE Type IN ('Washing Machine', 'Dryer')");
            migrationBuilder.Sql("UPDATE Facilities SET Type = 'Sports Court' WHERE Type = 'Badminton Court'");
            migrationBuilder.Sql("UPDATE Facilities SET Type = 'Study / Discussion Room' WHERE Type = 'Discussion Room'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("UPDATE Facilities SET Type = 'Washing Machine' WHERE Type = 'Laundry Machine'");
            migrationBuilder.Sql("UPDATE Facilities SET Type = 'Badminton Court' WHERE Type = 'Sports Court'");
            migrationBuilder.Sql("UPDATE Facilities SET Type = 'Discussion Room' WHERE Type = 'Study / Discussion Room'");
        }
    }
}
