using Trip.Domain.Entities;

namespace Trip.Application.Abstractions.Data;

public interface ITripCompensationRepository
{
    Task<TripCompensation?> GetAsync(long tripId, CancellationToken cancellationToken);
    Task<TripCompensation> RequestAsync(long tripId, CancellationToken cancellationToken);
    Task RequestForRejectedPaymentAsync(long tripId, long paymentId, decimal amount, CancellationToken cancellationToken);
}
