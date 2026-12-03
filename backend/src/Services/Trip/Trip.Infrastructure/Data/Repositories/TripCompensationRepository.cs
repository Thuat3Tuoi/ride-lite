using BuildingBlocks.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using RideLite.Messaging;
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
            if (existing.CompletedAt is null && existing.FailedAt is null)
            {
                db.Outbox.Add(OutboxMessage.Create(RideEventNames.CompensationRequested, tripId,
                    new CompensationRequested(existing.Id, existing.PaymentId, existing.Amount)));
                await db.SaveChangesAsync(cancellationToken);
            }

            return existing;
        }

        var trip = await db.Trips.AsNoTracking().SingleOrDefaultAsync(row => row.Id == tripId, cancellationToken)
            ?? throw new AppException(TripErrors.NotFound);
        if (trip.Status is not (TripStatus.PAID or TripStatus.COMPLETED) || trip.PaymentId is not long paymentId
            || trip.Cost is not decimal cost || cost <= 0)
        {
            throw new AppException(TripErrors.CompensationRequiresPayment);
        }

        return await CreateAsync(tripId, paymentId, cost, cancellationToken);
    }

    public async Task RequestForRejectedPaymentAsync(
        long tripId, long paymentId, decimal amount, CancellationToken cancellationToken)
    {
        var compensation = await GetAsync(tripId, cancellationToken)
            ?? await CreateAsync(tripId, paymentId, amount, cancellationToken);
        if (compensation.PaymentId != paymentId || compensation.Amount != amount)
        {
            throw new InvalidOperationException("Trip compensation already references a different payment.");
        }
    }

    private async Task<TripCompensation> CreateAsync(
        long tripId, long paymentId, decimal amount, CancellationToken cancellationToken)
    {
        var compensation = new TripCompensation(tripId, paymentId, amount);
        db.Compensations.Add(compensation);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
            return compensation;
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "PK_trip_compensations" })
        {
            if (db.Database.CurrentTransaction is not null)
            {
                // A serializable consumer needs a new snapshot to read the winning request.
                throw new AppException(TripErrors.ConcurrentStatusChange);
            }

            return await GetAsync(tripId, cancellationToken) ?? throw new InvalidOperationException("Compensation record disappeared.");
        }
    }
}
