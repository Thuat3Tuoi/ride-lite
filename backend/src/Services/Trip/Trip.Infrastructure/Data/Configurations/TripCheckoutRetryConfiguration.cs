using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Trip.Domain.Entities;

namespace Trip.Infrastructure.Data.Configurations;

public sealed class TripCheckoutRetryConfiguration : IEntityTypeConfiguration<TripCheckoutRetry>
{
    public void Configure(EntityTypeBuilder<TripCheckoutRetry> builder)
    {
        builder.ToTable("trip_checkout_retries");
        builder.HasKey(retry => retry.TripId);
        builder.Property(retry => retry.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(retry => retry.LastResult).HasConversion<string>().HasMaxLength(24);
        builder.Property(retry => retry.Version).IsConcurrencyToken();
        builder.HasIndex(retry => retry.NextAttemptAt);
    }
}
