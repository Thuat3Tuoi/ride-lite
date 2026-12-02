using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trip.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PersistCheckoutRetries : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trip_checkout_retries",
                columns: table => new
                {
                    TripId = table.Column<long>(type: "bigint", nullable: false),
                    CheckoutPaymentId = table.Column<long>(type: "bigint", nullable: true),
                    AwaitingPayment = table.Column<bool>(type: "boolean", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastResult = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    LastErrorCode = table.Column<int>(type: "integer", nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trip_checkout_retries", x => x.TripId);
                    table.ForeignKey(
                        name: "FK_trip_checkout_retries_trips_TripId",
                        column: x => x.TripId,
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_trip_checkout_retries_NextAttemptAt",
                table: "trip_checkout_retries",
                column: "NextAttemptAt");

            migrationBuilder.Sql(
                """
                INSERT INTO trip_checkout_retries
                    ("TripId", "AwaitingPayment", "Attempts", "Status", "NextAttemptAt", "Version")
                SELECT "Id", FALSE, 0, 'Pending', CURRENT_TIMESTAMP, gen_random_uuid()
                FROM trips
                WHERE "Status" = 'PAYMENT_PENDING' AND "PaymentAttemptId" IS NOT NULL AND "PaymentMethod" IS NOT NULL;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trip_checkout_retries");
        }
    }
}
