using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class ReconcileSettlementLedger : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                """
                LOCK TABLE payments, refunds, ledger_entries IN SHARE ROW EXCLUSIVE MODE;

                DO $$
                DECLARE
                    bad_ref text;
                BEGIN
                    SELECT "EntryRef" INTO bad_ref
                    FROM ledger_entries
                    GROUP BY "EntryRef"
                    HAVING count(DISTINCT ("PaymentId", "RefundId", "EntryType", "Amount", "DebitAccount", "CreditAccount")) > 1
                    ORDER BY "EntryRef"
                    LIMIT 1;
                    IF FOUND THEN
                        RAISE EXCEPTION 'Conflicting ledger entries for %', bad_ref;
                    END IF;

                    SELECT 'PAYMENT:' || "Id" INTO bad_ref
                    FROM payments
                    WHERE "Status" = 'Succeeded'
                        AND ("Amount" <= 0 OR coalesce(trim("ProviderTransactionId"), '') = '')
                    ORDER BY "Id"
                    LIMIT 1;
                    IF FOUND THEN
                        RAISE EXCEPTION 'Successful payment has invalid amount or missing receipt for %', bad_ref;
                    END IF;

                    SELECT 'REFUND:' || r."Id" INTO bad_ref
                    FROM refunds r
                    JOIN payments p ON p."Id" = r."PaymentId"
                    WHERE r."Status" = 'Succeeded'
                        AND (p."Status" <> 'Succeeded' OR r."Amount" <= 0
                            OR coalesce(trim(r."ProviderRefundId"), '') = '')
                    ORDER BY r."Id"
                    LIMIT 1;
                    IF FOUND THEN
                        RAISE EXCEPTION 'Successful refund has invalid source, amount or receipt for %', bad_ref;
                    END IF;

                    SELECT 'PAYMENT:' || p."Id" INTO bad_ref
                    FROM payments p
                    JOIN refunds r ON r."PaymentId" = p."Id" AND r."Status" = 'Succeeded'
                    GROUP BY p."Id"
                    HAVING sum(r."Amount") > p."Amount"
                    ORDER BY p."Id"
                    LIMIT 1;
                    IF FOUND THEN
                        RAISE EXCEPTION 'Successful refunds exceed the collected amount for %', bad_ref;
                    END IF;

                    SELECT l."EntryRef" INTO bad_ref
                    FROM ledger_entries l
                    JOIN payments p ON p."Id" = l."PaymentId"
                    LEFT JOIN refunds r ON r."Id" = l."RefundId"
                    WHERE p."Status" <> 'Succeeded'
                        OR trim(l."DebitAccount") = ''
                        OR trim(l."CreditAccount") = ''
                        OR upper(trim(l."DebitAccount")) = upper(trim(l."CreditAccount"))
                        OR (
                            (l."EntryType" = 'Payment' AND l."RefundId" IS NULL
                                AND l."EntryRef" = 'PAYMENT:' || p."Id" AND l."Amount" = p."Amount")
                            OR (l."EntryType" = 'Refund' AND r."PaymentId" = p."Id"
                                AND r."Status" = 'Succeeded'
                                AND l."EntryRef" = 'REFUND:' || r."Id" AND l."Amount" = r."Amount")
                        ) IS NOT TRUE
                    ORDER BY l."EntryRef"
                    LIMIT 1;
                    IF FOUND THEN
                        RAISE EXCEPTION 'Ledger entry disagrees with the confirmed transaction for %', bad_ref;
                    END IF;
                END $$;

                -- Equivalent postings can differ by ID and insertion time. Preserve the original ID.
                DELETE FROM ledger_entries l
                USING (
                    SELECT "EntryRef", min("Id") AS keep_id
                    FROM ledger_entries
                    GROUP BY "EntryRef"
                    HAVING count(*) > 1
                ) duplicates
                WHERE l."EntryRef" = duplicates."EntryRef" AND l."Id" <> duplicates.keep_id;

                INSERT INTO ledger_entries
                    ("PaymentId", "RefundId", "EntryType", "EntryRef", "DebitAccount", "CreditAccount", "Amount", "CreatedAt")
                SELECT p."Id", NULL, 'Payment', 'PAYMENT:' || p."Id",
                    CASE
                        WHEN p."PaymentMethod" IN ('CASH', 'CASH_INTERNAL') THEN 'CASH_CLEARING'
                        WHEN p."ProviderCode" = 'SEPAY' THEN 'SEPAY_CLEARING'
                        ELSE 'PAYMENT_CLEARING'
                    END,
                    'TRIP_REVENUE', p."Amount", coalesce(p."PaidAt", p."UpdatedAt")
                FROM payments p
                WHERE p."Status" = 'Succeeded'
                    AND NOT EXISTS (SELECT 1 FROM ledger_entries l WHERE l."EntryRef" = 'PAYMENT:' || p."Id");

                DO $$
                DECLARE
                    bad_ref text;
                BEGIN
                    SELECT reversal."EntryRef" INTO bad_ref
                    FROM ledger_entries reversal
                    JOIN ledger_entries collection ON collection."EntryRef" = 'PAYMENT:' || reversal."PaymentId"
                    WHERE reversal."EntryType" = 'Refund'
                        AND (reversal."DebitAccount" <> collection."CreditAccount"
                            OR reversal."CreditAccount" <> collection."DebitAccount")
                    ORDER BY reversal."EntryRef"
                    LIMIT 1;
                    IF FOUND THEN
                        RAISE EXCEPTION 'Refund ledger entry does not reverse the collection accounts for %', bad_ref;
                    END IF;
                END $$;

                INSERT INTO ledger_entries
                    ("PaymentId", "RefundId", "EntryType", "EntryRef", "DebitAccount", "CreditAccount", "Amount", "CreatedAt")
                SELECT r."PaymentId", r."Id", 'Refund', 'REFUND:' || r."Id",
                    l."CreditAccount", l."DebitAccount", r."Amount", coalesce(r."RefundedAt", r."UpdatedAt")
                FROM refunds r
                JOIN ledger_entries l ON l."EntryRef" = 'PAYMENT:' || r."PaymentId"
                WHERE r."Status" = 'Succeeded'
                    AND NOT EXISTS (SELECT 1 FROM ledger_entries existing WHERE existing."EntryRef" = 'REFUND:' || r."Id");
                """);

            migrationBuilder.DropIndex(
                name: "IX_ledger_entries_EntryRef",
                table: "ledger_entries");

            migrationBuilder.CreateIndex(
                name: "IX_ledger_entries_EntryRef",
                table: "ledger_entries",
                column: "EntryRef",
                unique: true);

            migrationBuilder.AddCheckConstraint(
                name: "CK_ledger_entries_DistinctAccounts",
                table: "ledger_entries",
                sql: "upper(trim(\"DebitAccount\")) <> upper(trim(\"CreditAccount\"))");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            // Retain the reconciled postings on schema rollback.
            migrationBuilder.DropIndex(
                name: "IX_ledger_entries_EntryRef",
                table: "ledger_entries");

            migrationBuilder.DropCheckConstraint(
                name: "CK_ledger_entries_DistinctAccounts",
                table: "ledger_entries");

            migrationBuilder.CreateIndex(
                name: "IX_ledger_entries_EntryRef",
                table: "ledger_entries",
                column: "EntryRef");
        }
    }
}
