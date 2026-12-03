using System;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class AddSePayV2Checkout : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.AddColumn<Guid>(
                name: "SePayBankAccountId",
                table: "payments",
                type: "uuid",
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SePayQrUrl",
                table: "payments",
                type: "character varying(1024)",
                maxLength: 1024,
                nullable: true);

            migrationBuilder.AddColumn<string>(
                name: "SePayVirtualAccount",
                table: "payments",
                type: "character varying(64)",
                maxLength: 64,
                nullable: true);

            migrationBuilder.CreateIndex(
                name: "IX_payments_SePayBankAccountId_SePayVirtualAccount",
                table: "payments",
                columns: new[] { "SePayBankAccountId", "SePayVirtualAccount" },
                unique: true);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_payments_SePayBankAccountId_SePayVirtualAccount",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "SePayBankAccountId",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "SePayQrUrl",
                table: "payments");

            migrationBuilder.DropColumn(
                name: "SePayVirtualAccount",
                table: "payments");
        }
    }
}
