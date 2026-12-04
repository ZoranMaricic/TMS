using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Tms.Modules.Fleet.Infrastructure.Migrations;

/// <summary>
/// Hand-written, timestamped far ahead so it always runs after the generated migrations (no model change): T12/T13 — the database itself refuses overlapping confirmed reservations.
/// period = [starts_at, ends_at) as a generated tstzrange; EXCLUDE USING gist on (resource_id =, period &&).
/// </summary>
[DbContext(typeof(FleetDbContext))]
[Migration("29990101000000_ReservationExclusion")]
public partial class ReservationExclusion : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("CREATE EXTENSION IF NOT EXISTS btree_gist;");
        migrationBuilder.Sql("""
            ALTER TABLE fleet.reservations
                ADD COLUMN period tstzrange GENERATED ALWAYS AS (tstzrange(starts_at, ends_at, '[)')) STORED;
            ALTER TABLE fleet.reservations
                ADD CONSTRAINT ex_reservations_no_overlap
                EXCLUDE USING gist (resource_id WITH =, period WITH &&) WHERE (status = 'Confirmed');
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql("""
            ALTER TABLE fleet.reservations DROP CONSTRAINT IF EXISTS ex_reservations_no_overlap;
            ALTER TABLE fleet.reservations DROP COLUMN IF EXISTS period;
            """);
    }
}
