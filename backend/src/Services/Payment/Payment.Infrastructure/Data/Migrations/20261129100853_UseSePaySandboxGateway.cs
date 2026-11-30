using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class UseSePaySandboxGateway : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_TripId_ActiveCheckout",
                table: "payments");

            migrationBuilder.AddColumn<string>(
                name: "InvoiceNumber",
                table: "payments",
                type: "character varying(36)",
                maxLength: 36,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_InvoiceNumber",
                table: "payments",
                column: "InvoiceNumber",
                unique: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_SePayGatewayTransactionId",
                table: "payments",
                column: "ProviderTransactionId",
                unique: true,
                filter: "\"CheckoutType\" = 'SePayGateway' AND \"ProviderTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payments_TripId_ActiveCheckout",
                table: "payments",
                column: "TripId",
                unique: true,
                filter: "(\"CheckoutType\" IN ('Cash', 'SePayGateway') AND \"Status\" IN ('Pending', 'Processing', 'Succeeded')) OR (\"CheckoutType\" = 'SePay' AND \"Status\" = 'Succeeded')");

            migrationBuilder.Sql("""
                INSERT INTO payment_methods ("Code", "Name")
                VALUES ('ONLINE', 'Thanh toán trực tuyến')
                ON CONFLICT ("Code") DO NOTHING;

                INSERT INTO payment_options ("MethodId", "ProviderId", "Code", "Name")
                SELECT m."Id", p."Id", 'SEPAY_GATEWAY', 'SePay Payment Gateway Sandbox'
                FROM payment_methods m CROSS JOIN payment_providers p
                WHERE m."Code" = 'ONLINE' AND p."Code" = 'SEPAY' AND p."HandlerType" = 'SePay'
                ON CONFLICT ("Code") DO NOTHING;

                UPDATE payment_options SET "Active" = FALSE WHERE "Code" = 'VIETQR_SEPAY';
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE payment_options SET "Active" = FALSE WHERE "Code" = 'SEPAY_GATEWAY';
                UPDATE payment_options SET "Active" = TRUE WHERE "Code" = 'VIETQR_SEPAY';
                """);

            migrationBuilder.DropIndex(
                name: "IX_payments_InvoiceNumber",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_SePayGatewayTransactionId",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_TripId_ActiveCheckout",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "InvoiceNumber",
                table: "payments");

            migrationBuilder.CreateIndex(
                name: "IX_payments_TripId_ActiveCheckout",
                table: "payments",
                column: "TripId",
                unique: true,
                filter: "\"CheckoutType\" IS NOT NULL AND \"Status\" IN ('Pending', 'Processing', 'Succeeded')");
        }
    }
}
