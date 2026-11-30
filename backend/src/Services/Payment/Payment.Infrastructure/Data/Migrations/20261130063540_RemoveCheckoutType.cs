using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveCheckoutType : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_SePayGatewayTransactionId",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_SePayTransactionId",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_TripId_ActiveCheckout",
                table: "payments");

            migrationBuilder.AddColumn<bool>(
                name: "IsTripCheckout",
                table: "payments",
                type: "boolean",
                nullable: false,
                defaultValue: false);

            migrationBuilder.Sql("""
                UPDATE payments
                SET "IsTripCheckout" = TRUE
                WHERE "CheckoutType" IN ('Cash', 'SePayGateway')
                   OR ("CheckoutType" = 'SePay' AND "Status" = 'Succeeded');
                """);

            migrationBuilder.DropColumn(
                name: "CheckoutType",
                table: "payments");

            migrationBuilder.CreateIndex(
                name: "IX_payments_SePayGatewayTransactionId",
                table: "payments",
                column: "ProviderTransactionId",
                unique: true,
                filter: "\"InvoiceNumber\" IS NOT NULL AND \"ProviderTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payments_SePayTransactionId",
                table: "payments",
                column: "ProviderTransactionId",
                unique: true,
                filter: "\"TransferCode\" IS NOT NULL AND \"ProviderTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payments_TripId_ActiveCheckout",
                table: "payments",
                column: "TripId",
                unique: true,
                filter: "\"IsTripCheckout\" AND \"Status\" IN ('Pending', 'Processing', 'Succeeded')");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_SePayGatewayTransactionId",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_SePayTransactionId",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_TripId_ActiveCheckout",
                table: "payments");

            migrationBuilder.AddColumn<string>(
                name: "CheckoutType",
                table: "payments",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE payments
                SET "CheckoutType" = CASE
                    WHEN "InvoiceNumber" IS NOT NULL THEN 'SePayGateway'
                    WHEN "TransferCode" IS NOT NULL THEN 'SePay'
                    WHEN "IsTripCheckout" THEN 'Cash'
                    ELSE NULL
                END;
                """);

            migrationBuilder.DropColumn(
                name: "IsTripCheckout",
                table: "payments");

            migrationBuilder.CreateIndex(
                name: "IX_payments_SePayGatewayTransactionId",
                table: "payments",
                column: "ProviderTransactionId",
                unique: true,
                filter: "\"CheckoutType\" = 'SePayGateway' AND \"ProviderTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payments_SePayTransactionId",
                table: "payments",
                column: "ProviderTransactionId",
                unique: true,
                filter: "\"CheckoutType\" = 'SePay' AND \"ProviderTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payments_TripId_ActiveCheckout",
                table: "payments",
                column: "TripId",
                unique: true,
                filter: "(\"CheckoutType\" IN ('Cash', 'SePayGateway') AND \"Status\" IN ('Pending', 'Processing', 'Succeeded')) OR (\"CheckoutType\" = 'SePay' AND \"Status\" = 'Succeeded')");
        }
    }
}
