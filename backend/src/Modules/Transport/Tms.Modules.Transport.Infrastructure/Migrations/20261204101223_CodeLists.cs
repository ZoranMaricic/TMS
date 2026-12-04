using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tms.Modules.Transport.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class CodeLists : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "delay_reason_code",
                schema: "transport",
                table: "trip_stops",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "goods_type_code",
                schema: "transport",
                table: "cargo_lots",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "packaging_code",
                schema: "transport",
                table: "cargo_lots",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "delay_reason_code",
                schema: "transport",
                table: "trip_stops");

            migrationBuilder.DropColumn(
                name: "goods_type_code",
                schema: "transport",
                table: "cargo_lots");

            migrationBuilder.DropColumn(
                name: "packaging_code",
                schema: "transport",
                table: "cargo_lots");
        }
    }
}
