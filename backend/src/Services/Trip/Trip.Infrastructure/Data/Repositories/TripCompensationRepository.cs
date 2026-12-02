using BuildingBlocks.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Trip.Application.Abstractions.Data;
using Trip.Domain.Entities;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;
using Trip.Infrastructure.Data.DataContext;

namespace Trip.Infrastructure.Data.Repositories;

public sealed class TripCompensationRepository(ApplicationDbContext db) : ITripCompensationRepository
{
    public Task<TripCompensation?> GetAsync(long tripId, CancellationToken cancellationToken) =>
        db.Compensations.AsNoTracking().SingleOrDefaultAsync(row => row.TripId == tripId, cancellationToken);

    public async Task<TripCompensation> RequestAsync(long tripId, CancellationToken cancellationToken)
    {
        var existing = await GetAsync(tripId, cancellationToken);
        if (existing is not null)
        {
            return existing;
        }

        var trip = await db.Trips.AsNoTracking().SingleOrDefaultAsync(row => row.Id == tripId, cancellationToken)
            ?? throw new AppException(TripErrors.NotFound);
        if (trip.Status is not (TripStatus.PAID or TripStatus.COMPLETED) || trip.PaymentId is not long paymentId || trip.Cost <= 0)
        {
            throw new AppException(TripErrors.CompensationRequiresPayment);
        }

        var compensation = new TripCompensation(tripId, paymentId, trip.Cost);
        db.Compensations.Add(compensation);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return compensation;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_trip_compensations" })
        {
            return await GetAsync(tripId, cancellationToken) ?? throw new InvalidOperationException("Compensation record disappeared.");
        }
    }
}
