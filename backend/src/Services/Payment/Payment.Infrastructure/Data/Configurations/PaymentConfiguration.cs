using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Infrastructure.Data.Configurations;

public sealed class PaymentConfiguration : IEntityTypeConfiguration<PaymentEntity>
{
    public void Configure(EntityTypeBuilder<PaymentEntity> builder)
    {
        builder.ToTable("payments");

        builder.HasKey(p => p.Id);
        builder.Property(p => p.Id)
            .ValueGeneratedOnAdd();

        builder.Property(p => p.TripId)
            .IsRequired();

        builder.Property(p => p.PaymentMethod)
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(p => p.ProviderCode)
            .HasMaxLength(32);

        builder.Property(p => p.ProviderTransactionId)
            .HasMaxLength(128)
            .IsRequired(false);

        builder.Property(p => p.ProviderOrderId).HasMaxLength(128);
        builder.Property(p => p.ProviderTransactionRecordId).HasMaxLength(128);

        builder.Property(p => p.SePayVirtualAccount).HasMaxLength(64);
        builder.Property(p => p.SePayQrUrl).HasMaxLength(1024);
        builder.HasIndex(p => new { p.SePayBankAccountId, p.SePayVirtualAccount }).IsUnique();

        builder.Property(p => p.GatewayToken)
            .HasMaxLength(255)
            .IsRequired(false);

        builder.Property(p => p.IsTripCheckout).HasDefaultValue(false);
        builder.Property(p => p.TransferCode).HasMaxLength(27);
        builder.Property(p => p.TransferBank).HasMaxLength(64);
        builder.Property(p => p.TransferGateway).HasMaxLength(64);
        builder.Property(p => p.TransferAccountNumber).HasMaxLength(64);
        builder.Property(p => p.InvoiceNumber).HasMaxLength(36);

        builder.Property(p => p.Amount)
            .HasPrecision(18, 2)
            .IsRequired();

        builder.Property(p => p.IdempotencyKey)
            .HasMaxLength(128)
            .IsRequired(false);

        builder.Property(p => p.Status)
            .HasConversion<string>()
            .HasMaxLength(32)
            .IsConcurrencyToken()
            .IsRequired();

        builder.Property(p => p.PaidAt)
            .IsRequired(false);

        builder.Property(p => p.CreatedAt)
            .IsRequired();

        builder.Property(p => p.UpdatedAt)
            .IsRequired();

        builder.HasIndex(p => p.TripId);

        builder.HasIndex(p => p.TripId, "IX_payments_TripId_ActiveCheckout")
            .IsUnique()
            .HasFilter("\"IsTripCheckout\" AND \"Status\" IN ('Pending', 'Processing', 'Succeeded')");

        builder.HasIndex(p => p.TransferCode)
            .IsUnique()
            .HasFilter("\"TransferCode\" IS NOT NULL");

        builder.HasIndex(p => p.InvoiceNumber).IsUnique();
        builder.HasIndex(p => p.ProviderTransactionRecordId).IsUnique();

        builder.HasIndex(p => p.ProviderTransactionId, "IX_payments_SePayTransactionId")
            .IsUnique()
            .HasFilter("\"TransferCode\" IS NOT NULL AND \"ProviderTransactionId\" IS NOT NULL");

        builder.HasIndex(p => p.ProviderTransactionId, "IX_payments_SePayGatewayTransactionId")
            .IsUnique()
            .HasFilter("\"InvoiceNumber\" IS NOT NULL AND \"ProviderTransactionId\" IS NOT NULL");

        builder.HasIndex(p => p.IdempotencyKey)
            .IsUnique()
            .HasFilter("\"IdempotencyKey\" IS NOT NULL");

        builder.HasMany(p => p.Refunds)
            .WithOne(r => r.Payment)
            .HasForeignKey(r => r.PaymentId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}

