using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Trip.Infrastructure.Data.DataContext;

namespace Trip.Infrastructure.Data.Migrations;

[DbContext(typeof(ApplicationDbContext))]
[Migration("20261202093000_QueueTripPaymentRequests")]
public sealed class QueueTripPaymentRequests : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            WITH queued AS (
                INSERT INTO event_outbox ("Id", "Name", "TripId", "Payload", "CreatedAt")
                SELECT trip."PaymentAttemptId", 'trip.payment-requested', trip."Id",
                    json_build_object('PaymentMethod', trip."PaymentMethod", 'Amount', trip."Cost")::text,
                    CURRENT_TIMESTAMP
                FROM trips trip
                JOIN trip_checkout_retries checkout ON checkout."TripId" = trip."Id"
                WHERE trip."Status" = 'PAYMENT_PENDING'
                    AND trip."PaymentAttemptId" IS NOT NULL AND trip."PaymentMethod" IS NOT NULL
                    AND checkout."Status" <> 'Succeeded'
                ON CONFLICT ("Id") DO NOTHING
                RETURNING "TripId"
            )
            UPDATE trip_checkout_retries checkout
            SET "Status" = 'Pending', "NextAttemptAt" = NULL, "Version" = gen_random_uuid()
            FROM queued WHERE checkout."TripId" = queued."TripId";
            """);
    }

    protected override void Down(MigrationBuilder migrationBuilder)
    {
        migrationBuilder.Sql(
            """
            UPDATE trip_checkout_retries checkout SET "NextAttemptAt" = CURRENT_TIMESTAMP
            FROM trips trip
            WHERE checkout."TripId" = trip."Id" AND checkout."Status" = 'Pending'
                AND checkout."NextAttemptAt" IS NULL AND trip."Status" = 'PAYMENT_PENDING';
            """);
    }
}
