using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace Payment.Infrastructure.Data.Migrations
{
    /// <inheritdoc />
    public partial class UniqueSettlementReceipt : Migration
    {
        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.CreateIndex(
                name: "IX_refunds_ProviderRefundId",
                table: "refunds",
                column: "ProviderRefundId",
                unique: true,
                filter: "\"ConfirmationSource\" = 'OperatorSettlementReceipt'");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.DropIndex(
                name: "IX_refunds_ProviderRefundId",
                table: "refunds");
        }
    }
}
