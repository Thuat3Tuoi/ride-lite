using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Trip.Domain.Entities;

namespace Trip.Infrastructure.Data.Configurations;

public sealed class TripDriverReleaseConfiguration : IEntityTypeConfiguration<TripDriverRelease>
{
    public void Configure(EntityTypeBuilder<TripDriverRelease> builder)
    {
        builder.ToTable("trip_driver_releases");
        builder.HasKey(release => release.TripId);
        builder.Property(release => release.Status).HasConversion<string>().HasMaxLength(24);
        builder.Property(release => release.LastResult).HasConversion<string>().HasMaxLength(24);
        builder.Property(release => release.Version).IsConcurrencyToken();
        builder.HasIndex(release => release.NextAttemptAt);
    }
}
