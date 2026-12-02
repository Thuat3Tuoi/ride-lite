using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trip.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AllowPendingTripQuote : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AlterColumn<decimal>(
                name: "Cost",
                table: "trips",
                type: "numeric(14,0)",
                precision: 14,
                scale: 0,
                nullable: true,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,0)",
                oldPrecision: 14);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE trips
                SET "Status" = 'CANCELLED', "CancelledBy" = 'SYSTEM',
                    "CancelReason" = 'The fare quote was pending when pending quotes were disabled.',
                    "CancelledAt" = CURRENT_TIMESTAMP, "UpdatedAt" = CURRENT_TIMESTAMP
                WHERE "Status" = 'REQUESTED' AND "Cost" IS NULL;

                UPDATE trips SET "Cost" = 0 WHERE "Cost" IS NULL;
                """);

            migrationBuilder.AlterColumn<decimal>(
                name: "Cost",
                table: "trips",
                type: "numeric(14,0)",
                precision: 14,
                nullable: false,
                oldClrType: typeof(decimal),
                oldType: "numeric(14,0)",
                oldPrecision: 14,
                oldScale: 0,
                oldNullable: true);
        }
    }
}
