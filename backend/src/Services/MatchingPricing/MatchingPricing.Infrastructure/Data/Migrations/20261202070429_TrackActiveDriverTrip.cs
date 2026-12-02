using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MatchingPricing.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class TrackActiveDriverTrip : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<long>(
                name: "ActiveTripId",
                table: "drivers",
                type: "bigint",
                nullable: true);

            migrationBuilder.Sql(
                """
                UPDATE drivers d
                SET "ActiveTripId" = recent."TripId"
                FROM (
                    SELECT DISTINCT ON ("DriverId") "DriverId", "TripId"
                    FROM driver_assignments
                    WHERE "Status" = 'ACCEPTED' AND "TripId" > 0
                    ORDER BY "DriverId", "RespondedAt" DESC NULLS LAST, "Id" DESC
                ) recent
                WHERE d."Id" = recent."DriverId" AND d."Status" = 'busy';
                """);

            migrationBuilder.AddCheckConstraint(
                name: "CK_drivers_active_trip",
                table: "drivers",
                sql: "\"ActiveTripId\" IS NULL OR (\"Status\" = 'busy' AND \"ActiveTripId\" > 0)");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropCheckConstraint(
                name: "CK_drivers_active_trip",
                table: "drivers");

            migrationBuilder.DropColumn(
                name: "ActiveTripId",
                table: "drivers");
        }
    }
}
