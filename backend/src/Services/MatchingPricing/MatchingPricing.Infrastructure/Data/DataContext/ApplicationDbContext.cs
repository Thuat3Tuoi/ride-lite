using MatchingPricing.Domain.Entities;
using Microsoft.EntityFrameworkCore;
using NetTopologySuite.Geometries;
using NetTopologySuite.IO;

namespace MatchingPricing.Infrastructure.Data.DataContext;

public sealed class ApplicationDbContext : DbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<Driver> Drivers => Set<Driver>();
    public DbSet<DriverAssignment> DriverAssignments => Set<DriverAssignment>();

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
