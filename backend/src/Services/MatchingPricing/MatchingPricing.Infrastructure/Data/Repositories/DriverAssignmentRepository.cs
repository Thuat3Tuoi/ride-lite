using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Domain.Entities;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Infrastructure.Data.DataContext;
using Microsoft.EntityFrameworkCore;

namespace MatchingPricing.Infrastructure.Data.Repositories;

public sealed class DriverAssignmentRepository : IDriverAssignmentRepository
{
    private readonly ApplicationDbContext _context;

    public DriverAssignmentRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public Task<long?> GetTripIdAsync(long assignmentId, CancellationToken cancellationToken)
    {
        return _context.DriverAssignments
            .Where(assignment => assignment.Id == assignmentId)
            .Select(assignment => (long?)assignment.TripId)
            .SingleOrDefaultAsync(cancellationToken);
    }

    public async Task<TResult> InTripTransactionAsync<TResult>(
        long tripId,
        Func<Task<TResult>> action,
        CancellationToken cancellationToken)
    {
        await using var transaction = _context.Database.CurrentTransaction is null
            ? await _context.Database.BeginTransactionAsync(cancellationToken)
            : null;
        if (_context.Database.IsNpgsql())
        {
            // Every assignment writer takes this lock before reading the trip's offer history.
            await _context.Database.ExecuteSqlInterpolatedAsync(
                $"SELECT pg_advisory_xact_lock({tripId})",
                cancellationToken);
        }

        var result = await action();
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
        
        return result;
    }

    public Task<long[]> GetTripIdsWithDueOffersAsync(DateTimeOffset now, long afterTripId, CancellationToken cancellationToken) =>
        _context.DriverAssignments
            .Where(offer => offer.TripId > afterTripId && offer.Status == AssignmentStatus.OFFERED && offer.ExpiresAt <= now)
            .Select(offer => offer.TripId)
            .Distinct()
            .OrderBy(tripId => tripId)
            .Take(32)
            .ToArrayAsync(cancellationToken);

    public async Task<DriverAssignment?> GetByIdAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        return await _context.DriverAssignments
            .FirstOrDefaultAsync(a => a.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<DriverAssignment>> GetByTripIdAsync(
        long tripId,
        CancellationToken cancellationToken = default)
    {
        return await _context.DriverAssignments
            .Include(a => a.Driver)
            .Where(a => a.TripId == tripId)
            .OrderByDescending(a => a.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DriverAssignment>> GetActiveOffersByDriverIdAsync(
        long driverId,
        DateTimeOffset now,
        CancellationToken cancellationToken = default)
    {
        return await _context.DriverAssignments
            .AsNoTracking()
            .Where(a => a.DriverId == driverId && a.Status == AssignmentStatus.OFFERED && a.ExpiresAt > now)
            .OrderByDescending(a => a.Id)
            .ToListAsync(cancellationToken);
    }

    public async Task<DriverAssignment?> GetAcceptedAssignmentForTripAsync(
        long tripId,
        CancellationToken cancellationToken = default)
    {
        return await _context.DriverAssignments
            .FirstOrDefaultAsync(a => a.TripId == tripId && a.Status == AssignmentStatus.ACCEPTED, cancellationToken);
    }

    public async Task AddAsync(
        DriverAssignment assignment,
        CancellationToken cancellationToken = default)
    {
        await _context.DriverAssignments.AddAsync(assignment, cancellationToken);
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        await _context.SaveChangesAsync(cancellationToken);
    }
}
