using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trip.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class QueueTripDriverRelease : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateTable(
                name: "trip_driver_releases",
                columns: table => new
                {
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
                    table.PrimaryKey("PK_trip_driver_releases", x => x.TripId);
                    table.ForeignKey(
                        name: "FK_trip_driver_releases_trips_TripId",
                        column: x => x.TripId,
                        principalTable: "trips",
                        principalColumn: "Id",
                        onDelete: ReferentialAction.Cascade);
                });

            migrationBuilder.CreateIndex(
                name: "IX_trip_driver_releases_NextAttemptAt",
                table: "trip_driver_releases",
                column: "NextAttemptAt");

            migrationBuilder.Sql(
                """
                INSERT INTO trip_driver_releases ("TripId", "Attempts", "Status", "NextAttemptAt", "Version")
                SELECT "Id", 0, 'Pending', CURRENT_TIMESTAMP, gen_random_uuid()
                FROM trips
                WHERE "DriverId" IS NOT NULL AND "Status" IN ('COMPLETED', 'CANCELLED');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropTable(
                name: "trip_driver_releases");
        }
    }
}
