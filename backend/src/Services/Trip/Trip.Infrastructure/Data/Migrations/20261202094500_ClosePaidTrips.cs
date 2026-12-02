using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Trip.Infrastructure.Data.DataContext;

namespace Trip.Infrastructure.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261202094500_ClosePaidTrips")]
public sealed class ClosePaidTrips : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            WITH closed AS (
                UPDATE trips
                SET "Status" = 'COMPLETED',
                    "CompletedAt" = COALESCE("CompletedAt", "PaidAt"),
                    "UpdatedAt" = CURRENT_TIMESTAMP
                WHERE "Status" = 'PAID' AND "PaymentId" > 0 AND "PaidAt" IS NOT NULL
                RETURNING "Id", "DriverId"
            ), queued_releases AS (
                INSERT INTO trip_driver_releases ("TripId", "Attempts", "Status", "NextAttemptAt", "Version")
                SELECT "Id", 0, 'Pending', CURRENT_TIMESTAMP, gen_random_uuid()
                FROM closed WHERE "DriverId" IS NOT NULL
                ON CONFLICT ("TripId") DO NOTHING
            )
            INSERT INTO event_outbox ("Id", "Name", "TripId", "Payload", "CreatedAt")
            SELECT gen_random_uuid(), 'trip.ride-completed', "Id",
                json_build_object('DriverId', "DriverId")::text, CURRENT_TIMESTAMP
            FROM closed WHERE "DriverId" IS NOT NULL;
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        // Settled trips may already have released their drivers.
    }
}
