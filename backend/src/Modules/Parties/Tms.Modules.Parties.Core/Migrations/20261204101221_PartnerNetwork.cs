using System;
using System.Collections.Generic;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tms.Modules.Parties.Core.Migrations
{
    /// <inheritdoc />
    public partial class PartnerNetwork : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "carrier_status",
                schema: "parties",
                table: "parties",
                type: "character varying(20)",
                maxLength: 20,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "cmr_note",
                schema: "parties",
                table: "parties",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "cmr_valid_until",
                schema: "parties",
                table: "parties",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "contact_name",
                schema: "parties",
                table: "parties",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "fleet_description",
                schema: "parties",
                table: "parties",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<DateOnly>(
                name: "licence_valid_until",
                schema: "parties",
                table: "parties",
                type: "date",
                nullable: true);

            migrationBuilder.AddColumn<int>(
                name: "partner_since",
                schema: "parties",
                table: "parties",
                type: "integer",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "status_note",
                schema: "parties",
                table: "parties",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.CreateTable(
                name: "carrier_document_requests",
                schema: "parties",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type_codes = table.Column<List<string>>(type: "text[]", nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    requested_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    requested_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    fulfilled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_carrier_document_requests", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "carrier_documents",
                schema: "parties",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    type_code = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    valid_until = table.Column<DateOnly>(type: "date", nullable: true),
                    document_id = table.Column<Guid>(type: "uuid", nullable: true),
                    added_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    added_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_carrier_documents", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "partner_offers",
                schema: "parties",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    party_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_number = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    price = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    note = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    decline_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    created_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    decided_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_partner_offers", x => x.id);
                    table.CheckConstraint("ck_partner_offers_price", "price > 0");
                });

            migrationBuilder.CreateIndex(
                name: "ix_carrier_document_requests_party_id",
                schema: "parties",
                table: "carrier_document_requests",
                column: "party_id");

            migrationBuilder.CreateIndex(
                name: "ix_carrier_documents_party_id",
                schema: "parties",
                table: "carrier_documents",
                column: "party_id");

            migrationBuilder.CreateIndex(
                name: "ix_partner_offers_party_id",
                schema: "parties",
                table: "partner_offers",
                column: "party_id");

            migrationBuilder.CreateIndex(
                name: "ix_partner_offers_trip_id",
                schema: "parties",
                table: "partner_offers",
                column: "trip_id");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "carrier_document_requests",
                schema: "parties");

            migrationBuilder.DropTable(
                name: "carrier_documents",
                schema: "parties");

            migrationBuilder.DropTable(
                name: "partner_offers",
                schema: "parties");

            migrationBuilder.DropColumn(
                name: "carrier_status",
                schema: "parties",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "cmr_note",
                schema: "parties",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "cmr_valid_until",
                schema: "parties",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "contact_name",
                schema: "parties",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "fleet_description",
                schema: "parties",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "licence_valid_until",
                schema: "parties",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "partner_since",
                schema: "parties",
                table: "parties");

            migrationBuilder.DropColumn(
                name: "status_note",
                schema: "parties",
                table: "parties");
        }
    }
}
