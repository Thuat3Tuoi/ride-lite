using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class RecordSePayReconciliation : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<string>(
                name: "ConfirmationSource",
                table: "refunds",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ConfirmedBy",
                table: "refunds",
                type: "text",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProviderConfirmationStatus",
                table: "refunds",
                type: "character varying(32)",
                maxLength: 32,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProviderOrderId",
                table: "payments",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "ProviderTransactionRecordId",
                table: "payments",
                type: "character varying(128)",
                maxLength: 128,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_ProviderTransactionRecordId",
                table: "payments",
                column: "ProviderTransactionRecordId",
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_ProviderTransactionRecordId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "ConfirmationSource",
                table: "refunds");

            migrationBuilder.DropColumn(
                name: "ConfirmedBy",
                table: "refunds");

            migrationBuilder.DropColumn(
                name: "ProviderConfirmationStatus",
                table: "refunds");

            migrationBuilder.DropColumn(
                name: "ProviderOrderId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "ProviderTransactionRecordId",
                table: "payments");
        }
    }
}
