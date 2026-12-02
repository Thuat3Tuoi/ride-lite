using MatchingPricing.Domain.Entities;
using MatchingPricing.Domain.Enumerators;
using Microsoft.EntityFrameworkCore;
using RideLite.Messaging;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;

namespace MatchingPricing.Infrastructure.Data.DataContext;

public sealed class ApplicationDbContext : EventDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<DriverAssignment> DriverAssignments => Set<DriverAssignment>();

    protected override IEnumerable<OutboxMessage> GetEvents()
    {
        foreach (var entry in ChangeTracker.Entries<DriverAssignment>())
        {
            if (ChangedTo(entry, entry.Property(row => row.Status), AssignmentStatus.ACCEPTED))
            {
                yield return OutboxMessage.Create(RideEventNames.TripAccepted, entry.Entity.TripId,
                    new DriverAssigned(entry.Entity.DriverId));
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);

        var location = modelBuilder.Entity<Driver>().Property(driver => driver.Location);
        if (Database.IsNpgsql())
        {
            location.HasConversion(
                text => ReadLocation(text!),
                point => FormattableString.Invariant($"SRID={point.SRID};POINT({point.X} {point.Y})"));
        }
        else
        {
            location.HasColumnType("TEXT");

            // SQLite needs a numeric representation for DateTimeOffset comparisons.
            modelBuilder.Entity<DriverAssignment>().Property(assignment => assignment.ExpiresAt)
                .HasConversion(
                    expiresAt => expiresAt.UtcTicks,
                    ticks => new DateTimeOffset(ticks, TimeSpan.Zero));
        }
    }

    private static Point ReadLocation(string location)
    {
        const string prefix = "SRID=4326;";
        var point = (Point)new WKTReader().Read(location[prefix.Length..]);
        point.SRID = 4326;
        return point;
    }
}
