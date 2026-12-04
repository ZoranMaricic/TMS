using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tms.Modules.Fleet.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class VehicleCategory : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "category",
                schema: "fleet",
                table: "vehicles",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "category",
                schema: "fleet",
                table: "vehicles");
        }
    }
}
