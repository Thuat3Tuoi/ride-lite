using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class DropPaymentCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "PaymentMethod",
                table: "payments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProviderCode",
                table: "payments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.Sql("""
                UPDATE payments p
                SET "PaymentMethod" = o."Code",
                    "ProviderCode" = CASE
                        WHEN configured."HandlerType" = 'SePay'
                          OR (SELECT resolved."HandlerType" FROM payment_providers resolved WHERE resolved."Id" = p."ProviderId") = 'SePay'
                        THEN 'SEPAY'
                        ELSE COALESCE((SELECT resolved."Code" FROM payment_providers resolved WHERE resolved."Id" = p."ProviderId"),
                                      configured."Code")
                    END
                FROM payment_options o
                JOIN payment_providers configured ON configured."Id" = o."ProviderId"
                WHERE o."Id" = p."PaymentOptionId";
                """);

            migrationBuilder.AlterColumn<string>(
                name: "PaymentMethod",
                table: "payments",
                type: "character varying(32)",
                maxLength: 32,
                nullable: false,
                oldClrType: typeof(string),
                oldType: "character varying(32)",
                oldMaxLength: 32,
                oldNullable: true);

            migrationBuilder.DropForeignKey(
                name: "FK_payments_payment_options_PaymentOptionId",
                table: "payments");

            migrationBuilder.DropForeignKey(
                name: "FK_payments_payment_providers_ProviderId",
                table: "payments");

            migrationBuilder.DropTable(
                name: "payment_options");

            migrationBuilder.DropTable(
                name: "payment_methods");

            migrationBuilder.DropTable(
                name: "payment_providers");

            migrationBuilder.DropIndex(
                name: "IX_payments_PaymentOptionId",
                table: "payments");

            migrationBuilder.DropIndex(
                name: "IX_payments_ProviderId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "PaymentOptionId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "ProviderId",
                table: "payments");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder) =>
            throw new NotSupportedException("The dropped payment catalog cannot be reconstructed from transaction codes.");
    }
}
