using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Trip.Infrastructure.Data.DataContext;

namespace Trip.Infrastructure.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261203102000_ReleaseDroppedOffDrivers")]
public sealed class ReleaseDroppedOffDrivers : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            INSERT INTO trip_driver_releases ("TripId", "Attempts", "Status", "NextAttemptAt", "Version")
            SELECT "Id", 0, 'Pending', CURRENT_TIMESTAMP, gen_random_uuid()
            FROM trips
            WHERE "DriverId" IS NOT NULL AND "DroppedOffAt" IS NOT NULL AND "Status" IN ('PAYMENT_PENDING', 'PAYMENT_FAILED', 'PAID')
            ON CONFLICT ("TripId") DO NOTHING;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // A driver may already have accepted another trip.
    }
}
