using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class FlattenSePayPaymentMethods : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                INSERT INTO payment_methods ("Code", "Name")
                VALUES
                    ('BANK_TRANSFER', 'QR ngân hàng'),
                    ('CARD', 'Thẻ quốc tế'),
                    ('NAPAS_BANK_TRANSFER', 'QR NAPAS')
                ON CONFLICT ("Code") DO UPDATE SET "Active" = TRUE
                WHERE payment_methods."Name" = EXCLUDED."Name";

                INSERT INTO payment_options ("MethodId", "ProviderId", "Code", "Name")
                SELECT m."Id", p."Id", m."Code", m."Name"
                FROM payment_methods m CROSS JOIN payment_providers p
                WHERE m."Code" IN ('BANK_TRANSFER', 'CARD', 'NAPAS_BANK_TRANSFER')
                  AND p."Code" = 'SEPAY' AND p."HandlerType" = 'SePay'
                ON CONFLICT ("Code") DO UPDATE SET "Active" = TRUE
                WHERE payment_options."ProviderId" = EXCLUDED."ProviderId"
                  AND payment_options."MethodId" = EXCLUDED."MethodId";

                UPDATE payment_options o SET "Active" = FALSE
                FROM payment_providers p
                WHERE o."ProviderId" = p."Id" AND p."Code" = 'SEPAY'
                  AND o."Code" = 'SEPAY_GATEWAY';

                UPDATE payment_methods m SET "Active" = FALSE
                WHERE m."Code" IN ('ONLINE', 'VIETQR')
                  AND NOT EXISTS (
                    SELECT 1 FROM payment_options o WHERE o."MethodId" = m."Id" AND o."Active"
                  );
                """);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql("""
                UPDATE payment_options o SET "Active" = (o."Code" = 'SEPAY_GATEWAY')
                FROM payment_providers p
                WHERE o."ProviderId" = p."Id" AND p."Code" = 'SEPAY'
                  AND o."Code" IN ('SEPAY_GATEWAY', 'BANK_TRANSFER', 'CARD', 'NAPAS_BANK_TRANSFER');

                UPDATE payment_methods SET "Active" = TRUE WHERE "Code" IN ('ONLINE', 'VIETQR');

                UPDATE payment_methods m SET "Active" = FALSE
                WHERE m."Code" IN ('BANK_TRANSFER', 'CARD', 'NAPAS_BANK_TRANSFER')
                  AND NOT EXISTS (
                    SELECT 1 FROM payment_options o WHERE o."MethodId" = m."Id" AND o."Active"
                  );
                """);
        }
    }
}
