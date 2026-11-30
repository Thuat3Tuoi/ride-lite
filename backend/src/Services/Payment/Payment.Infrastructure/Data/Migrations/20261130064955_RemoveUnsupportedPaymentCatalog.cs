using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RemoveUnsupportedPaymentCatalog : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO payment_methods ("Code", "Name")
                VALUES ('CASH', 'Tiền mặt'), ('BANK_TRANSFER', 'QR ngân hàng'),
                       ('CARD', 'Thẻ quốc tế'), ('NAPAS_BANK_TRANSFER', 'QR NAPAS')
                ON CONFLICT ("Code") DO NOTHING;

                UPDATE payment_options o SET "MethodId" = m."Id"
                FROM payment_methods m, payment_providers p
                WHERE m."Code" = o."Code" AND p."Id" = o."ProviderId" AND o."MethodId" <> m."Id"
                  AND ((o."Code" = 'CASH' AND p."HandlerType" = 'Cod')
                    OR (o."Code" IN ('BANK_TRANSFER', 'CARD', 'NAPAS_BANK_TRANSFER') AND p."HandlerType" = 'SePay'));

                WITH retired AS (
                    SELECT o."Id", EXISTS (SELECT 1 FROM payments e WHERE e."PaymentOptionId" = o."Id") AS referenced
                    FROM payment_options o JOIN payment_providers p ON p."Id" = o."ProviderId"
                    WHERE NOT ((o."Code" = 'CASH' AND p."HandlerType" = 'Cod')
                       OR (o."Code" IN ('BANK_TRANSFER', 'CARD', 'NAPAS_BANK_TRANSFER') AND p."HandlerType" = 'SePay'))
                ), removed AS (
                    DELETE FROM payment_options o USING retired r
                    WHERE o."Id" = r."Id" AND NOT r.referenced
                )
                UPDATE payment_options o
                SET "Active" = FALSE,
                    "Code" = CASE WHEN o."Code" IN ('CASH', 'BANK_TRANSFER', 'CARD', 'NAPAS_BANK_TRANSFER')
                                  THEN 'RETIRED_' || o."Id" ELSE o."Code" END
                FROM retired r WHERE o."Id" = r."Id" AND r.referenced;

                INSERT INTO payment_options ("MethodId", "ProviderId", "Code", "Name")
                SELECT m."Id", p."Id", m."Code", m."Name"
                FROM payment_methods m CROSS JOIN payment_providers p
                WHERE (m."Code" = 'CASH' AND p."Code" = 'CASH' AND p."HandlerType" = 'Cod')
                   OR (m."Code" IN ('BANK_TRANSFER', 'CARD', 'NAPAS_BANK_TRANSFER')
                       AND p."Code" = 'SEPAY' AND p."HandlerType" = 'SePay')
                ON CONFLICT ("Code") DO NOTHING;

                DELETE FROM payment_methods m
                WHERE m."Code" NOT IN ('CASH', 'BANK_TRANSFER', 'CARD', 'NAPAS_BANK_TRANSFER')
                  AND NOT EXISTS (SELECT 1 FROM payment_options o WHERE o."MethodId" = m."Id");

                UPDATE payment_methods SET "Active" = FALSE
                WHERE "Code" NOT IN ('CASH', 'BANK_TRANSFER', 'CARD', 'NAPAS_BANK_TRANSFER');

                DELETE FROM payment_providers p
                WHERE p."HandlerType" NOT IN ('Cod', 'SePay')
                  AND NOT EXISTS (SELECT 1 FROM payment_options o WHERE o."ProviderId" = p."Id")
                  AND NOT EXISTS (SELECT 1 FROM payments e WHERE e."ProviderId" = p."Id");

                UPDATE payment_providers SET "Active" = FALSE
                WHERE "HandlerType" NOT IN ('Cod', 'SePay');
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Removed unused catalog definitions cannot be reconstructed on downgrade.
        }
    }
}
