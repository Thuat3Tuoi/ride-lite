using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Trip.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddTripQuoteConfirmationLifecycle : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            // Older Docker databases already have the column under a different migration ID.
            migrationBuilder.Sql("""
                ALTER TABLE trips ADD COLUMN IF NOT EXISTS "QuoteConfirmedAt" timestamp with time zone;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropColumn(
                name: "QuoteConfirmedAt",
                table: "trips");
        }
    }
}
