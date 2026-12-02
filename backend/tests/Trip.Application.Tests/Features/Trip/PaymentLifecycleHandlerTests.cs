using BuildingBlocks.SharedKernel.Exceptions;
using BuildingBlocks.SharedKernel.Retry;
using Trip.Application.Features.DriverRelease;
using Trip.Application.Features.Trip.Commands.CancelTrip;
using Trip.Application.Features.Trip.Commands.ConfirmTripQuote;
using Trip.Application.Features.Trip.Commands.DropOffTrip;
using Trip.Application.Features.Trip.Commands.MarkTripPaid;
using Trip.Application.Features.Trip.Commands.MarkTripPaymentFailed;
using Trip.Application.Features.Trip.Commands.RejectTripQuote;
using Trip.Application.Features.Trip.Commands.RetryTripPayment;
using Trip.Application.Features.Trip.Queries.GetTripQuote;
using Trip.Application.Tests.Fakes;
using Trip.Domain.Enumerators;
using Trip.Domain.Errors;
using Xunit;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Tests.Features.Trip;

public class PaymentLifecycleHandlerTests
{
    private readonly FakeTripRepository _tripRepo = new();
    private readonly FakePricingService _pricingService = new();
    private readonly FakeTripServiceClients _serviceClients = new();
    private readonly ManualClock _clock = new();

    private sealed class ManualClock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = DateTimeOffset.UtcNow;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private async Task<TripEntity> CreateAndStartTripAsync()
    {
        var trip = TripEntity.Create(
            1L,
            "Pickup Address",
            10.7725m,
            106.6980m,
            "Dropoff Address",
            10.7950m,
            106.7218m,
            50000m,
            autoConfirmQuote: true
        );
        trip.AcceptDriver(42L);
        trip.DriverArrive();
        trip.StartTrip();
        await _tripRepo.AddAsync(trip);
        return trip;
    }

    [Fact]
    public async Task ConfirmTripQuote_WhenRequested_ShouldTransitionToSearchingDriver()
    {
        var trip = TripEntity.Create(1L, "Pickup", 10m, 106m, "Dropoff", 10.5m, 106.5m, 50000m, autoConfirmQuote: false);
        await _tripRepo.AddAsync(trip);
        var handler = new ConfirmTripQuoteHandler(_tripRepo, _tripRepo, _serviceClients);

        var result = await handler.HandleAsync(new ConfirmTripQuoteCommand(trip.Id));

        Assert.Equal("SEARCHING_DRIVER", result.Status);
        Assert.Equal(TripStatus.SEARCHING_DRIVER, trip.Status);
        Assert.NotNull(trip.QuoteConfirmedAt);
    }

    [Fact]
    public async Task RejectTripQuote_WhenRequested_ShouldTransitionToCancelled()
    {
        var trip = TripEntity.Create(1L, "Pickup", 10m, 106m, "Dropoff", 10.5m, 106.5m, 50000m, autoConfirmQuote: false);
        await _tripRepo.AddAsync(trip);
        var handler = new RejectTripQuoteHandler(_tripRepo, _tripRepo);

        var result = await handler.HandleAsync(new RejectTripQuoteCommand(trip.Id, "Fare too high"));

        Assert.Equal("CANCELLED", result.Status);
        Assert.Equal(TripStatus.CANCELLED, trip.Status);
        Assert.Equal("Fare too high", trip.CancelReason);
        Assert.Equal(CancelledBy.RIDER, trip.CancelledBy);
    }

    [Fact]
    public async Task GetTripQuote_ShouldReturnCalculatedFare()
    {
        _pricingService.FixedFare = 75000m;
        var handler = new GetTripQuoteHandler(_pricingService);

        var result = await handler.HandleAsync(new GetTripQuoteQuery(10.77m, 106.69m, 10.79m, 106.72m));

        Assert.Equal(75000m, result.EstimatedFare);
    }

    [Fact]
    public async Task DropOffTrip_WhenInProgress_ShouldTransitionToPaymentPending()
    {
        var trip = await CreateAndStartTripAsync();
        var handler = new DropOffTripHandler(_tripRepo, _tripRepo, _serviceClients);

        var result = await handler.HandleAsync(new DropOffTripCommand(trip.Id));

        Assert.Equal("PAYMENT_PENDING", result.Status);
        Assert.Equal(TripStatus.PAYMENT_PENDING, trip.Status);
        Assert.NotNull(trip.DroppedOffAt);
        Assert.Null(result.PaymentId);
        Assert.Null(result.CheckoutUrl);
        Assert.Equal("CASH", trip.PaymentMethod);
        Assert.NotNull(trip.PaymentAttemptId);
        Assert.Equal(RetryStatus.Pending, trip.CheckoutRetry!.Status);
        Assert.Empty(_serviceClients.MethodLookups);
    }

    [Fact]
    public async Task DropOffTrip_WhenSearchingDriver_ShouldThrowInvalidStatusTransition()
    {
        var trip = TripEntity.Create(1L, "Pickup", 10m, 106m, "Dropoff", 10.5m, 106.5m, 50000m, autoConfirmQuote: true);
        await _tripRepo.AddAsync(trip);
        var handler = new DropOffTripHandler(_tripRepo, _tripRepo, _serviceClients);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            handler.HandleAsync(new DropOffTripCommand(trip.Id)));

        Assert.Equal(TripErrors.InvalidStatusTransition.Code, ex.Error.Code);
    }

    [Fact]
    public async Task DropOffTrip_WhenCatalogIsUnavailable_SavesSelectionAndKeepsTheAttempt()
    {
        var trip = await CreateAndStartTripAsync();
        var handler = new DropOffTripHandler(_tripRepo, _tripRepo, _serviceClients);
        _serviceClients.PaymentUnavailable = true;

        var first = await handler.HandleAsync(new DropOffTripCommand(trip.Id, "bank_transfer"));
        var attemptId = trip.PaymentAttemptId;
        var repeated = await handler.HandleAsync(new DropOffTripCommand(trip.Id));

        Assert.True(_tripRepo.Saved);
        Assert.Equal(TripStatus.PAYMENT_PENDING, trip.Status);
        Assert.Equal("BANK_TRANSFER", trip.PaymentMethod);
        Assert.NotNull(attemptId);
        Assert.Equal(attemptId, trip.PaymentAttemptId);
        Assert.Equal(first, repeated);
        Assert.Equal("BANK_TRANSFER", Assert.Single(_serviceClients.MethodLookups));

        var conflict = await Assert.ThrowsAsync<AppException>(() =>
            handler.HandleAsync(new DropOffTripCommand(trip.Id, "CASH")));
        Assert.Equal(TripErrors.PaymentCheckoutConflict, conflict.Error);
    }

    [Fact]
    public async Task DropOffTrip_WhenSelectedMethodIsUnavailable_LeavesTripInProgress()
    {
        var trip = await CreateAndStartTripAsync();
        var handler = new DropOffTripHandler(_tripRepo, _tripRepo, _serviceClients);
        _serviceClients.PaymentMethodAvailable = false;

        var failure = await Assert.ThrowsAsync<AppException>(() =>
            handler.HandleAsync(new DropOffTripCommand(trip.Id, "CARD")));

        Assert.Equal(TripErrors.InvalidPaymentMethod, failure.Error);
        Assert.Equal("CARD", Assert.Single(_serviceClients.MethodLookups));
        Assert.Equal(TripStatus.IN_PROGRESS, trip.Status);
        Assert.Null(trip.PaymentAttemptId);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task MarkTripPaid_WhenPaymentArrives_ShouldCompleteTripAndQueueDriverRelease(bool failedBeforeConfirmation)
    {
        var trip = await CreateAndStartTripAsync();
        trip.DropOff();
        if (failedBeforeConfirmation)
        {
            trip.MarkPaymentFailed("Confirmation timeout");
        }

        var handler = new MarkTripPaidHandler(_tripRepo, _tripRepo);

        var result = await handler.HandleAsync(new MarkTripPaidCommand(trip.Id, 12345L));
        var release = trip.DriverRelease;
        var repeated = await handler.HandleAsync(new MarkTripPaidCommand(trip.Id, 12345L));

        Assert.Equal("COMPLETED", result.Status);
        Assert.Equal(TripStatus.COMPLETED, trip.Status);
        Assert.Equal(12345L, result.PaymentId);
        Assert.NotNull(trip.PaidAt);
        Assert.Equal(trip.PaidAt, trip.CompletedAt);
        Assert.Null(trip.PaymentFailureReason);
        Assert.Equal(RetryStatus.Pending, release!.Status);
        Assert.Same(release, trip.DriverRelease);
        Assert.Equal(result, repeated);
        Assert.True(_tripRepo.Saved);
    }

    [Fact]
    public async Task MarkTripPaymentFailed_WhenPaymentPending_ShouldTransitionToPaymentFailed()
    {
        var trip = await CreateAndStartTripAsync();
        trip.DropOff();
        var handler = new MarkTripPaymentFailedHandler(_tripRepo, _tripRepo);

        var result = await handler.HandleAsync(new MarkTripPaymentFailedCommand(trip.Id, "Network timeout"));

        Assert.Equal("PAYMENT_FAILED", result.Status);
        Assert.Equal(TripStatus.PAYMENT_FAILED, trip.Status);
        Assert.Equal("Network timeout", result.FailureReason);
    }

    [Fact]
    public async Task RetryTripPayment_WhenPaymentFailed_ShouldTransitionBackToPaymentPending()
    {
        var trip = await CreateAndStartTripAsync();
        trip.DropOff();
        trip.MarkPaymentFailed("Payment declined");
        var handler = new RetryTripPaymentHandler(_tripRepo, _tripRepo);

        var result = await handler.HandleAsync(new RetryTripPaymentCommand(trip.Id));

        Assert.Equal("PAYMENT_PENDING", result.Status);
        Assert.Equal(TripStatus.PAYMENT_PENDING, trip.Status);
    }

    [Fact]
    public async Task RetryTripPayment_WhenAwaitingCheckout_RequeuesTheSameAttempt()
    {
        var trip = await CreateAndStartTripAsync();
        var dropOff = new DropOffTripHandler(_tripRepo, _tripRepo, _serviceClients);
        await dropOff.HandleAsync(new DropOffTripCommand(trip.Id));
        var attemptId = trip.PaymentAttemptId;

        var retry = new RetryTripPaymentHandler(_tripRepo, _tripRepo);
        var result = await retry.HandleAsync(new RetryTripPaymentCommand(trip.Id));

        Assert.Equal("PAYMENT_PENDING", result.Status);
        Assert.Null(result.PaymentId);
        Assert.Equal(attemptId, trip.PaymentAttemptId);
        Assert.Equal(attemptId, Assert.Single(_tripRepo.RequeuedPaymentAttempts));
    }

    [Fact]
    public async Task CancelTrip_AfterPayment_ShouldThrowAlreadyCompleted()
    {
        var trip = await CreateAndStartTripAsync();
        trip.DropOff();
        trip.MarkPaymentSuccessful(99L);
        var delivery = new DriverReleaseDelivery(_tripRepo, _serviceClients, new RetryExecutor(new RetryOptions(), _clock));
        var handler = new CancelTripHandler(_tripRepo, _tripRepo, delivery);

        var ex = await Assert.ThrowsAsync<AppException>(() =>
            handler.HandleAsync(new CancelTripCommand(trip.Id, CancelledBy.RIDER, "Changed mind")));

        Assert.Equal(TripErrors.AlreadyCompleted.Code, ex.Error.Code);
    }
}
