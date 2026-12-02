using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class PersistTripPaymentSync : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trip_payment_sync",
                columns: table => new
                {
                    PaymentId = table.Column<long>(type: "bigint", nullable: false),
                    TripId = table.Column<long>(type: "bigint", nullable: false),
                    Attempts = table.Column<int>(type: "integer", nullable: false),
                    Status = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: false),
                    NextAttemptAt = table.Column<DateTime>(type: "timestamp with time zone", nullable: true),
                    LastResult = table.Column<string>(type: "character varying(24)", maxLength: 24, nullable: true),
                    LastErrorCode = table.Column<int>(type: "integer", nullable: true),
                    Version = table.Column<Guid>(type: "uuid", nullable: false)
                },
                constraints: table =>
                {
                    table.PrimaryKey("PK_trip_payment_sync", x => x.PaymentId);
                    table.ForeignKey(
                        name: "FK_trip_payment_sync_payments_PaymentId",
                        column: x => x.PaymentId,
                        principalTable: "payments",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_trip_payment_sync_NextAttemptAt",
                table: "trip_payment_sync",
                column: "NextAttemptAt");

            migrationBuilder.Sql(
                """
                INSERT INTO trip_payment_sync
                    ("PaymentId", "TripId", "Attempts", "Status", "NextAttemptAt", "Version")
                SELECT "Id", "TripId", 0, 'Pending', CURRENT_TIMESTAMP, gen_random_uuid()
                FROM payments
                WHERE "IsTripCheckout" AND "Status" = 'Succeeded';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trip_payment_sync");
        }
    }
}
