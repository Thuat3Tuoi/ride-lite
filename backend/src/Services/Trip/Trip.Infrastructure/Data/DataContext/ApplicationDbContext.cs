using Microsoft.EntityFrameworkCore;
using RideLite.Messaging;
using Trip.Domain.Entities;
using Trip.Domain.Enumerators;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Infrastructure.Data.DataContext;

public sealed class ApplicationDbContext : EventDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Rider> Riders => Set<Rider>();
    public DbSet<TripEntity> Trips => Set<TripEntity>();

    public DbSet<TripCompensation> Compensations => Set<TripCompensation>();

    protected override IEnumerable<BusinessOutcome> GetBusinessOutcomes()
    {
        foreach (var entry in ChangeTracker.Entries<TripEntity>())
        {
            var status = entry.Property(row => row.Status);
            if (status.OriginalValue != TripStatus.SEARCHING_DRIVER)
            {
                continue;
            }

            if (ChangedTo(entry, status, TripStatus.DRIVER_ACCEPTED))
            {
                yield return RideLiteTelemetry.BookingMatched;
            }
            else if (ChangedTo(entry, status, TripStatus.NO_DRIVER_FOUND))
            {
                yield return RideLiteTelemetry.BookingNoDriver;
            }
            else if (ChangedTo(entry, status, TripStatus.CANCELLED))
            {
                yield return RideLiteTelemetry.BookingCancelled;
            }
        }
    }

    protected override IEnumerable<OutboxMessage> GetEvents()
    {
        foreach (var entry in ChangeTracker.Entries<TripEntity>())
        {
            var attempt = entry.Property(trip => trip.PaymentAttemptId);
            if (attempt.CurrentValue is Guid attemptId && ChangedTo(entry, attempt, attempt.CurrentValue)
                && entry.Entity is { Status: TripStatus.PAYMENT_PENDING, PaymentMethod: { } method })
            {
                var cost = entry.Entity.Cost ?? throw new InvalidOperationException("Payment requires a confirmed trip fare.");
                yield return OutboxMessage.Create(RideEventNames.TripPaymentRequested, entry.Entity.Id,
                    new TripPaymentRequested(method, cost), attemptId);
            }

            if (entry.Entity.DriverId is not long driverId)
            {
                continue;
            }

            var status = entry.Property(trip => trip.Status);
            if (ChangedTo(entry, status, TripStatus.COMPLETED))
            {
                yield return OutboxMessage.Create(RideEventNames.RideCompleted, entry.Entity.Id, new DriverAssigned(driverId));
            }
            else if (ChangedTo(entry, status, TripStatus.CANCELLED))
            {
                yield return OutboxMessage.Create(RideEventNames.RideCancelled, entry.Entity.Id, new DriverAssigned(driverId));
            }
        }

        foreach (var entry in ChangeTracker.Entries<TripCompensation>().Where(entry => entry.State == EntityState.Added))
        {
            var row = entry.Entity;
            yield return OutboxMessage.Create(RideEventNames.CompensationRequested, row.TripId,
                new CompensationRequested(row.Id, row.PaymentId, row.Amount));
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
        var compensation = modelBuilder.Entity<TripCompensation>();
        compensation.ToTable("trip_compensations");
        compensation.HasKey(row => row.TripId);
        compensation.Property(row => row.TripId).ValueGeneratedNever();
        compensation.Property(row => row.Amount).HasPrecision(14, 0);
        compensation.HasOne<TripEntity>().WithOne().HasForeignKey<TripCompensation>(row => row.TripId);
    }
}

