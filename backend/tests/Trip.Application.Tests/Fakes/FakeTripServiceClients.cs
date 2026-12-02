using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Payment;
using Trip.Application.Abstractions.Pricing;
using Trip.Domain.Errors;

namespace Trip.Application.Tests.Fakes;

public sealed class FakeTripServiceClients : ITripMatchingClient, ITripPaymentClient
{
    public List<string> MethodLookups { get; } = [];
    public List<long> DriverReleases { get; } = [];
    public bool PaymentMethodAvailable { get; set; } = true;
    public bool PaymentUnavailable { get; set; }

    public Task StartMatchingAsync(long tripId, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task ReleaseDriverAsync(long tripId, CancellationToken cancellationToken)
    {
        DriverReleases.Add(tripId);
        return Task.CompletedTask;
    }

    public Task<bool> IsMethodAvailableAsync(string paymentMethod, CancellationToken cancellationToken)
    {
        MethodLookups.Add(paymentMethod);
        if (PaymentUnavailable)
        {
            throw new AppException(TripErrors.PaymentServiceUnavailable);
        }

        return Task.FromResult(PaymentMethodAvailable);
    }
}
