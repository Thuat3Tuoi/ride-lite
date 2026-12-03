using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Abstractions.Pricing;
using Trip.Domain.Errors;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Features.Trip.Commands.CreateTrip;

public sealed class CreateTripHandler : ICommandHandler<CreateTripCommand, CreateTripResult>
{
    private readonly ITripWriter _tripWriter;
    private readonly IRiderRepository _riderRepository;
    private readonly IPricingService _pricingService;
    private readonly ITripMatchingClient _matchingClient;

    public CreateTripHandler(
        ITripWriter tripWriter,
        IRiderRepository riderRepository,
        IPricingService pricingService,
        ITripMatchingClient matchingClient)
    {
        _tripWriter = tripWriter;
        _riderRepository = riderRepository;
        _pricingService = pricingService;
        _matchingClient = matchingClient;
    }

    public async Task<CreateTripResult> HandleAsync(
        CreateTripCommand command,
        CancellationToken cancellationToken = default)
    {
        var rider = await _riderRepository.GetByIdAsync(command.RiderId, cancellationToken);
        if (rider is null)
        {
            throw new AppException(TripErrors.RiderNotFound);
        }

        var trip = TripEntity.Create(
            command.RiderId,
            command.PickupAddress,
            command.PickupLatitude,
            command.PickupLongitude,
            command.DropoffAddress,
            command.DropoffLatitude,
            command.DropoffLongitude,
            cost: null,
            autoConfirmQuote: false
        );

        await _tripWriter.AddAsync(trip, cancellationToken);
        await _tripWriter.SaveChangesAsync(cancellationToken);

        TripFare fare;
        try
        {
            fare = await _pricingService.CalculateFareAsync(trip, _tripWriter, cancellationToken);
        }
        catch (AppException exception) when (exception.Error == TripErrors.MatchingPricingUnavailable)
        {
            return ToResult(trip);
        }

        trip.RecordQuote(fare.Amount, fare.PricingMethod);
        var quoteChanged = HasQuoteChanged(command, trip);
        var autoConfirm = command.AutoConfirmQuote && !quoteChanged;
        if (autoConfirm)
        {
            trip.ConfirmQuote();
        }

        try
        {
            await _tripWriter.SaveChangesAsync(cancellationToken);
        }
        catch (AppException exception) when (exception.Error == TripErrors.ConcurrentStatusChange)
        {
            await _tripWriter.ReloadAsync(trip, cancellationToken);
            return ToResult(trip, quoteChanged: HasQuoteChanged(command, trip));
        }

        if (autoConfirm)
        {
            try
            {
                await _matchingClient.StartMatchingAsync(trip, _tripWriter, cancellationToken);
                await _tripWriter.ReloadAsync(trip, cancellationToken);
            }
            catch (AppException exception) when (exception.Error == TripErrors.MatchingPricingUnavailable)
            {
                return ToResult(trip, dispatchPending: true);
            }
        }

        return ToResult(trip, quoteChanged: quoteChanged);
    }

    private static bool HasQuoteChanged(CreateTripCommand command, TripEntity trip) =>
        command.ExpectedFare is decimal expectedFare && trip.Cost is decimal actualFare
        && (expectedFare != actualFare || command.ExpectedPricingMethod != trip.PricingMethod);

    private static CreateTripResult ToResult(TripEntity trip, bool dispatchPending = false, bool quoteChanged = false) =>
        new(
            trip.Id,
            trip.DriverId,
            trip.RiderId,
            trip.PickupAddress,
            trip.PickupLatitude,
            trip.PickupLongitude,
            trip.DropoffAddress,
            trip.DropoffLatitude,
            trip.DropoffLongitude,
            trip.Cost,
            trip.Status.ToString(),
            trip.CreatedAt,
            trip.UpdatedAt,
            dispatchPending,
            trip.PricingMethod,
            quoteChanged
        );
}
