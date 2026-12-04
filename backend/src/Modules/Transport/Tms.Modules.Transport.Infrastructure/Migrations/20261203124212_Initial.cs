using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tms.Modules.Transport.Infrastructure.Migrations
{
    /// <inheritdoc />
    public partial class Initial : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.EnsureSchema(
                name: "transport");

            migrationBuilder.CreateTable(
                name: "activity_log",
                schema: "transport",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: true),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: true),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    recorded_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    actor_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    actor_kind = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    code = table.Column<string>(type: "character varying(100)", maxLength: 100, nullable: false),
                    @params = table.Column<string>(name: "params", type: "jsonb", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_activity_log", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "inbox_messages",
                schema: "transport",
                columns: table => new
                {
                    message_id = table.Column<Guid>(type: "uuid", nullable: false),
                    handler = table.Column<string>(type: "character varying(300)", maxLength: 300, nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_inbox_messages", x => new { x.message_id, x.handler });
                });

            migrationBuilder.CreateTable(
                name: "number_series",
                schema: "transport",
                columns: table => new
                {
                    series = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    year = table.Column<int>(type: "integer", nullable: false),
                    next_value = table.Column<long>(type: "bigint", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_number_series", x => new { x.series, x.year });
                });

            migrationBuilder.CreateTable(
                name: "orders",
                schema: "transport",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    client_id = table.Column<Guid>(type: "uuid", nullable: false),
                    client_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    client_reference = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    team = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    quote_id = table.Column<Guid>(type: "uuid", nullable: true),
                    quote_number = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    quote_version = table.Column<int>(type: "integer", nullable: true),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    pickup_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    pickup_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    pickup_city = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    pickup_country = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    pickup_time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    pickup_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    pickup_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivery_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    delivery_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    delivery_city = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: true),
                    delivery_country = table.Column<string>(type: "character varying(2)", maxLength: 2, nullable: true),
                    delivery_time_zone = table.Column<string>(type: "character varying(64)", maxLength: 64, nullable: true),
                    delivery_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivery_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    notes = table.Column<string>(type: "character varying(4000)", maxLength: 4000, nullable: true),
                    owner_user_id = table.Column<Guid>(type: "uuid", nullable: true),
                    owner_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    created_by_id = table.Column<Guid>(type: "uuid", nullable: false),
                    created_by_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    handed_over_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancelled_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    cancellation_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_orders", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "outbox_messages",
                schema: "transport",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    name = table.Column<string>(type: "character varying(200)", maxLength: 200, nullable: false),
                    payload = table.Column<string>(type: "jsonb", maxLength: 500, nullable: false),
                    occurred_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    processed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    attempts = table.Column<int>(type: "integer", nullable: false),
                    last_error = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_outbox_messages", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "trip_plan_versions",
                schema: "transport",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: false),
                    version_no = table.Column<int>(type: "integer", nullable: false),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    confirmed_by = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    snapshot = table.Column<string>(type: "jsonb", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trip_plan_versions", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "trips",
                schema: "transport",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    number = table.Column<string>(type: "character varying(30)", maxLength: 30, nullable: false),
                    plan_date = table.Column<DateOnly>(type: "date", nullable: false),
                    carrier_type = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    vehicle_id = table.Column<Guid>(type: "uuid", nullable: true),
                    vehicle_label = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    trailer_id = table.Column<Guid>(type: "uuid", nullable: true),
                    trailer_label = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    driver_id = table.Column<Guid>(type: "uuid", nullable: true),
                    driver_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    subcontractor_id = table.Column<Guid>(type: "uuid", nullable: true),
                    subcontractor_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    subcontractor_confirmed = table.Column<bool>(type: "boolean", nullable: false),
                    capacity_pallets = table.Column<int>(type: "integer", nullable: true),
                    capacity_kg = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    plan_state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    execution_state = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    plan_version = table.Column<int>(type: "integer", nullable: false),
                    driver_ack_version = table.Column<int>(type: "integer", nullable: true),
                    driver_ack_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    conflict_codes = table.Column<string>(type: "character varying(1000)", maxLength: 1000, nullable: true),
                    last_change_reason = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    confirmed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    completed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    eta = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    created_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false),
                    xmin = table.Column<uint>(type: "xid", rowVersion: true, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trips", x => x.id);
                });

            migrationBuilder.CreateTable(
                name: "cargo_lots",
                schema: "transport",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    code = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    pallets = table.Column<int>(type: "integer", nullable: true),
                    mass_kg = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    ldm = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    adr = table.Column<bool>(type: "boolean", nullable: false),
                    parent_lot_id = table.Column<Guid>(type: "uuid", nullable: true),
                    split_from_pallets = table.Column<int>(type: "integer", nullable: true)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_cargo_lots", x => x.id);
                    table.ForeignKey(
                        name: "fk_cargo_lots_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "transport",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "order_sales_lines",
                schema: "transport",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    sort = table.Column<int>(type: "integer", nullable: false),
                    description = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    quantity = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: false),
                    unit = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    amount = table.Column<decimal>(type: "numeric(18,2)", precision: 18, scale: 2, nullable: false),
                    currency = table.Column<string>(type: "character varying(3)", maxLength: 3, nullable: false),
                    locked_from_quote = table.Column<bool>(type: "boolean", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_order_sales_lines", x => x.id);
                    table.ForeignKey(
                        name: "fk_order_sales_lines_orders_order_id",
                        column: x => x.order_id,
                        principalSchema: "transport",
                        principalTable: "orders",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trip_loads",
                schema: "transport",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: false),
                    leg_id = table.Column<Guid>(type: "uuid", nullable: false),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_id = table.Column<Guid>(type: "uuid", nullable: false),
                    order_number = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    lot_code = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    pallets = table.Column<int>(type: "integer", nullable: true),
                    mass_kg = table.Column<decimal>(type: "numeric(18,3)", precision: 18, scale: 3, nullable: true),
                    pickup_stop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    drop_stop_id = table.Column<Guid>(type: "uuid", nullable: false),
                    is_current = table.Column<bool>(type: "boolean", nullable: false),
                    assigned_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trip_loads", x => x.id);
                    table.ForeignKey(
                        name: "fk_trip_loads_trips_trip_id",
                        column: x => x.trip_id,
                        principalSchema: "transport",
                        principalTable: "trips",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "trip_stops",
                schema: "transport",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    trip_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    planned_arrival = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    planned_departure = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    window_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    window_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    instructions = table.Column<string>(type: "character varying(2000)", maxLength: 2000, nullable: true),
                    contact_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    contact_phone = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    arrived_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    work_done_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    departed_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    location_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    location_city = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    location_country = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    location_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    location_time_zone = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_trip_stops", x => x.id);
                    table.ForeignKey(
                        name: "fk_trip_stops_trips_trip_id",
                        column: x => x.trip_id,
                        principalSchema: "transport",
                        principalTable: "trips",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateTable(
                name: "legs",
                schema: "transport",
                columns: table => new
                {
                    id = table.Column<Guid>(type: "uuid", nullable: false),
                    lot_id = table.Column<Guid>(type: "uuid", nullable: false),
                    seq = table.Column<int>(type: "integer", nullable: false),
                    status = table.Column<string>(type: "character varying(20)", maxLength: 20, nullable: false),
                    ready_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    ready_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    due_from = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    due_to = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    delivered_at = table.Column<DateTimeOffset>(type: "timestamp with time zone", nullable: true),
                    distance_km = table.Column<decimal>(type: "numeric(10,1)", precision: 10, scale: 1, nullable: true),
                    from_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    from_city = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    from_country = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    from_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    from_time_zone = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    to_address = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    to_city = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    to_country = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false),
                    to_name = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: true),
                    to_time_zone = table.Column<string>(type: "character varying(500)", maxLength: 500, nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("pk_legs", x => x.id);
                    table.ForeignKey(
                        name: "fk_legs_cargo_lots_lot_id",
                        column: x => x.lot_id,
                        principalSchema: "transport",
                        principalTable: "cargo_lots",
                        principalColumn: "id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "ix_activity_log_order_id",
                schema: "transport",
                table: "activity_log",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_activity_log_trip_id",
                schema: "transport",
                table: "activity_log",
                column: "trip_id");

            migrationBuilder.CreateIndex(
                name: "ix_cargo_lots_order_id",
                schema: "transport",
                table: "cargo_lots",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_legs_lot_id_seq",
                schema: "transport",
                table: "legs",
                columns: new[] { "lot_id", "seq" });

            migrationBuilder.CreateIndex(
                name: "ix_order_sales_lines_order_id",
                schema: "transport",
                table: "order_sales_lines",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_orders_number",
                schema: "transport",
                table: "orders",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_orders_quote_id",
                schema: "transport",
                table: "orders",
                column: "quote_id");

            migrationBuilder.CreateIndex(
                name: "ix_outbox_messages_occurred_at",
                schema: "transport",
                table: "outbox_messages",
                column: "occurred_at",
                filter: "processed_at IS NULL");

            migrationBuilder.CreateIndex(
                name: "ix_trip_loads_order_id",
                schema: "transport",
                table: "trip_loads",
                column: "order_id");

            migrationBuilder.CreateIndex(
                name: "ix_trip_loads_trip_id_leg_id",
                schema: "transport",
                table: "trip_loads",
                columns: new[] { "trip_id", "leg_id" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ux_trip_loads_current_leg",
                schema: "transport",
                table: "trip_loads",
                column: "leg_id",
                unique: true,
                filter: "is_current");

            migrationBuilder.CreateIndex(
                name: "ix_trip_plan_versions_trip_id_version_no",
                schema: "transport",
                table: "trip_plan_versions",
                columns: new[] { "trip_id", "version_no" },
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trip_stops_trip_id",
                schema: "transport",
                table: "trip_stops",
                column: "trip_id");

            migrationBuilder.CreateIndex(
                name: "ix_trips_number",
                schema: "transport",
                table: "trips",
                column: "number",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "ix_trips_plan_date",
                schema: "transport",
                table: "trips",
                column: "plan_date");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "activity_log",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "inbox_messages",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "legs",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "number_series",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "order_sales_lines",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "outbox_messages",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "trip_loads",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "trip_plan_versions",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "trip_stops",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "cargo_lots",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "trips",
                schema: "transport");

            migrationBuilder.DropTable(
                name: "orders",
                schema: "transport");
        }
    }
}
