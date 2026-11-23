using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trip.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTripPaymentLifecycleStates : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "DroppedOffAt",
                table: "trips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<DateTimeOffset>(
                name: "PaidAt",
                table: "trips",
                type: "timestamp with time zone",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "PaymentFailureReason",
                table: "trips",
                type: "character varying(500)",
                maxLength: 500,
                nullable: true);

            migrationBuilder.AddColumn<long>(
                name: "PaymentId",
                table: "trips",
                type: "bigint",
                nullable: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "DroppedOffAt",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "PaidAt",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "PaymentFailureReason",
                table: "trips");

            migrationBuilder.DropColumn(
                name: "PaymentId",
                table: "trips");
        }
    }
}
