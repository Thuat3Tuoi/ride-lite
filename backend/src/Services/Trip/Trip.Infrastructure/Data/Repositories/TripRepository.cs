using BuildingBlocks.SharedKernel.Exceptions;
using BuildingBlocks.SharedKernel.Retry;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RideLite.Messaging;
using Trip.Domain.Entities;
using Trip.Application.Abstractions.Data;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;
using Trip.Infrastructure.Data.DataContext;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Infrastructure.Data.Repositories;

public sealed class TripRepository : ITripReader, ITripWriter
{
    private readonly ApplicationDbContext _context;

    public TripRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<TripEntity?> GetByIdAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Trips
            .Include(t => t.Rider)
            .Include(t => t.CheckoutRetry)
            .Include(t => t.DriverRelease)
            .FirstOrDefaultAsync(t => t.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<TripEntity>> GetByRiderIdAsync(
        long riderId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Trips
            .Include(t => t.Rider)
            .Where(t => t.RiderId == riderId)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TripEntity>> GetByDriverIdAsync(
        long driverId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Trips
            .Include(t => t.Rider)
            .Where(t => t.DriverId == driverId)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TripEntity>> GetByStatusAsync(
        TripStatus status,
        CancellationToken cancellationToken = default)
    {
        return await _context.Trips
            .Include(t => t.Rider)
            .Where(t => t.Status == status)
            .OrderByDescending(t => t.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<TripEntity>> GetAllAsync(
        int page = 1,
        int pageSize = 20,
        CancellationToken cancellationToken = default)
    {
        return await _context.Trips
            .Include(t => t.Rider)
            .AsNoTracking()
            .OrderByDescending(t => t.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(
        TripEntity trip,
        CancellationToken cancellationToken = default)
    {
        await _context.Trips.AddAsync(trip, cancellationToken);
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
            throw new AppException(TripErrors.ConcurrentStatusChange);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_trip_driver_releases" })
        {
            throw new AppException(TripErrors.ConcurrentStatusChange);
        }
    }

    public Task ReloadAsync(TripEntity trip, CancellationToken cancellationToken) =>
        _context.Entry(trip).ReloadAsync(cancellationToken);

    public async Task RequeuePaymentRequestAsync(Guid attemptId, CancellationToken cancellationToken)
    {
        await _context.Outbox
            .Where(message => message.Id == attemptId && message.Name == RideEventNames.TripPaymentRequested
                && message.PublishedAt != null
                && _context.Trips.Any(trip => trip.Id == message.TripId && trip.PaymentAttemptId == attemptId
                    && trip.Status == TripStatus.PAYMENT_PENDING && trip.CheckoutRetry != null
                    && trip.CheckoutRetry.Status == RetryStatus.Pending))
            .ExecuteUpdateAsync(update => update.SetProperty(message => message.PublishedAt, (DateTimeOffset?)null),
                cancellationToken);
    }

    public Task<long[]> GetDueDriverReleaseIdsAsync(DateTime now, CancellationToken cancellationToken) =>
        _context.Set<TripDriverRelease>()
            .Where(release => release.NextAttemptAt <= now
                && (release.Status == RetryStatus.Pending || release.Status == RetryStatus.Running))
            .OrderBy(release => release.NextAttemptAt)
            .ThenBy(release => release.TripId)
            .Select(release => release.TripId)
            .Take(32)
            .ToArrayAsync(cancellationToken);

    public async Task<bool> TrySaveRetryAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateConcurrencyException)
        {
            return false;
        }
    }
}

