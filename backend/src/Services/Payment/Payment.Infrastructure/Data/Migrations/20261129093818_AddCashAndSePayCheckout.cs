using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddCashAndSePayCheckout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "CheckoutType",
                table: "payments",
                type: "character varying(16)",
                maxLength: 16,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferAccountNumber",
                table: "payments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferBank",
                table: "payments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferCode",
                table: "payments",
                type: "character varying(27)",
                maxLength: 27,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "TransferGateway",
                table: "payments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_SePayTransactionId",
                table: "payments",
                column: "ProviderTransactionId",
                unique: true,
                filter: "\"CheckoutType\" = 'SePay' AND \"ProviderTransactionId\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payments_TransferCode",
                table: "payments",
                column: "TransferCode",
                unique: true,
                filter: "\"TransferCode\" IS NOT NULL");

            migrationBuilder.CreateIndex(
                name: "IX_payments_TripId_ActiveCheckout",
                table: "payments",
                column: "TripId",
                unique: true,
                filter: "\"CheckoutType\" IS NOT NULL AND \"Status\" IN ('Pending', 'Processing', 'Succeeded')");

            migrationBuilder.Sql("""
                INSERT INTO payment_methods ("Code", "Name")
                VALUES ('CASH', 'Tiền mặt'), ('VIETQR', 'Chuyển khoản VietQR')
                ON CONFLICT ("Code") DO NOTHING;

                INSERT INTO payment_providers ("Code", "Name", "HandlerType")
                VALUES ('CASH', 'Tiền mặt', 'Cod'), ('SEPAY', 'SePay', 'SePay')
                ON CONFLICT ("Code") DO NOTHING;

                INSERT INTO payment_options ("MethodId", "ProviderId", "Code", "Name")
                SELECT m."Id", p."Id", 'CASH', 'Tiền mặt'
                FROM payment_methods m CROSS JOIN payment_providers p
                WHERE m."Code" = 'CASH' AND p."Code" = 'CASH' AND p."HandlerType" = 'Cod'
                UNION ALL
                SELECT m."Id", p."Id", 'VIETQR_SEPAY', 'VietQR qua SePay'
                FROM payment_methods m CROSS JOIN payment_providers p
                WHERE m."Code" = 'VIETQR' AND p."Code" = 'SEPAY' AND p."HandlerType" = 'SePay'
                ON CONFLICT ("Code") DO NOTHING;
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_SePayTransactionId",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_TransferCode",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_TripId_ActiveCheckout",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "CheckoutType",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "TransferAccountNumber",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "TransferBank",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "TransferCode",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "TransferGateway",
                table: "payments");
        }
    }
}
