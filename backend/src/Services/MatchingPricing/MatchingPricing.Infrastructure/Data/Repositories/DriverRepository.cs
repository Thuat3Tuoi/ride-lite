using BuildingBlocks.SharedKernel.Exceptions;
using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Domain.Entities;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Domain.Errors;
using MatchingPricing.Domain.Geography;
using MatchingPricing.Infrastructure.Data.DataContext;
using Microsoft.EntityFrameworkCore;

namespace MatchingPricing.Infrastructure.Data.Repositories;

public sealed class DriverRepository : IDriverRepository
{
    private readonly ApplicationDbContext _context;

    public DriverRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Driver?> GetByIdAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Drivers
            .Include(d => d.Assignments)
            .FirstOrDefaultAsync(d => d.Id == id, cancellationToken);
    }

    public async Task<Driver?> GetByPhoneNumberAsync(
        string phoneNumber,
        CancellationToken cancellationToken = default)
    {
        return await _context.Drivers
            .Include(d => d.Assignments)
            .FirstOrDefaultAsync(d => d.PhoneNumber == phoneNumber, cancellationToken);
    }

    public Task<Driver?> GetForUpdateAsync(long id, CancellationToken cancellationToken)
    {
        // Accept and release hold the driver row lock inside their assignment transaction.
        var drivers = _context.Database.IsNpgsql()
            ? _context.Drivers.FromSqlInterpolated($"""SELECT * FROM drivers WHERE "Id" = {id} FOR UPDATE""")
            : _context.Drivers;
        return drivers.SingleOrDefaultAsync(driver => driver.Id == id, cancellationToken);
    }

    public async Task<bool> ExistsByPhoneNumberAsync(
        string phoneNumber,
        CancellationToken cancellationToken = default)
    {
        return await _context.Drivers
            .AnyAsync(d => d.PhoneNumber == phoneNumber, cancellationToken);
    }

    public async Task<IReadOnlyList<Driver>> GetAllAsync(
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        return await _context.Drivers
            .AsNoTracking()
            .OrderBy(d => d.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Driver>> GetAvailableNearbyDriversAsync(
        decimal pickupLatitude,
        decimal pickupLongitude,
        double maxRadiusKm = 10.0,
        int limit = 10,
        long[]? excludedDriverIds = null,
        CancellationToken cancellationToken = default)
    {
        var freshnessThreshold = DateTimeOffset.UtcNow.AddHours(-1);
        var excluded = excludedDriverIds ?? [];

        if (_context.Database.IsNpgsql())
        {
            return await _context.Drivers.FromSql($"""
                SELECT d.*
                FROM drivers AS d
                CROSS JOIN (
                    SELECT ST_SetSRID(ST_MakePoint({(double)pickupLongitude}, {(double)pickupLatitude}), 4326)::geography AS point
                ) AS pickup
                WHERE d."Status" = 'available'
                  AND d."Latitude" IS NOT NULL AND d."Longitude" IS NOT NULL
                  AND d."LocationUpdatedAt" >= {freshnessThreshold}
                  AND d."Id" <> ALL ({excluded})
                  AND ST_DWithin(d."Location", pickup.point, {maxRadiusKm * 1000}, false)
                ORDER BY ST_Distance(d."Location", pickup.point, false), d."Id"
                LIMIT {limit}
                """).AsNoTracking().ToListAsync(cancellationToken);
        }

        // The SQLite integration-test provider has no PostGIS geography functions.
        var drivers = await _context.Drivers
            .AsNoTracking()
            .Where(d => d.Status == DriverStatus.available &&
                        d.Location != null && d.Latitude != null && d.Longitude != null &&
                        !excluded.Contains(d.Id))
            .ToListAsync(cancellationToken);

        return drivers
            .Where(d => d.LocationUpdatedAt >= freshnessThreshold)
            .Select(d => new
            {
                Driver = d,
                Distance = GeoDistance.KilometersBetween(pickupLatitude, pickupLongitude, d.Latitude!.Value, d.Longitude!.Value)
            })
            .Where(x => x.Distance <= maxRadiusKm)
            .OrderBy(x => x.Distance)
            .ThenBy(x => x.Driver.Id)
            .Take(limit)
            .Select(x => x.Driver)
            .ToList();
    }

    public async Task AddAsync(
        Driver driver,
        CancellationToken cancellationToken = default)
    {
        await _context.Drivers.AddAsync(driver, cancellationToken);
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new AppException(MatchingPricingErrors.DriverAvailabilityConflict);
        }
    }
}
