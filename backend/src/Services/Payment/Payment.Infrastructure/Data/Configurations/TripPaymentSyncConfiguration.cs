using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Payment.Domain.Entities;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Infrastructure.Data.Configurations;

public sealed class TripPaymentSyncConfiguration : IEntityTypeConfiguration<TripPaymentSync>
{
    public void Configure(EntityTypeBuilder<TripPaymentSync> builder)
    {
        builder.ToTable("trip_payment_sync");
        builder.HasKey(sync => sync.PaymentId);
        builder.Property(sync => sync.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(sync => sync.LastResult).HasConversion<string>().HasMaxLength(24);
        builder.Property(sync => sync.Version).IsConcurrencyToken();
        builder.HasIndex(sync => sync.NextAttemptAt);
        builder.HasOne<PaymentEntity>().WithOne().HasForeignKey<TripPaymentSync>(sync => sync.PaymentId);
    }
}
