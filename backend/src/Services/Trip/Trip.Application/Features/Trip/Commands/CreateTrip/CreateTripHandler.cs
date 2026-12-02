using BuildingBlocks.SharedKernel.Exceptions;
using Trip.Application.Abstractions.Data;
using Trip.Application.Abstractions.Messaging;
using Trip.Application.Abstractions.Pricing;
using Trip.Domain.Errors;
using TripEntity = Trip.Domain.Entities.Trip;

namespace Trip.Application.Features.Trip.Commands.CreateTrip;

public sealed class CreateTripHandler : ICommandHandler<CreateTripCommand, CreateTripResult>
{
    private readonly ITripRepository _tripRepository;
    private readonly IRiderRepository _riderRepository;
    private readonly IPricingService _pricingService;
    private readonly ITripMatchingClient _matchingClient;

    public CreateTripHandler(
        ITripRepository tripRepository,
        IRiderRepository riderRepository,
        IPricingService pricingService,
        ITripMatchingClient matchingClient)
    {
        _tripRepository = tripRepository;
        _riderRepository = riderRepository;
        _pricingService = pricingService;
        _matchingClient = matchingClient;
    }

    public async Task<CreateTripResult> HandleAsync(
        CreateTripCommand command,
        CancellationToken cancellationToken = default)
    {
        // 1. Verify rider exists
        var rider = await _riderRepository.GetByIdAsync(command.RiderId, cancellationToken);
        if (rider is null)
        {
            throw new AppException(TripErrors.RiderNotFound);
        }

        // 2. Calculate fare via Pricing Service (Authoritative fare, never trust client)
        var fare = await _pricingService.CalculateFareAsync(
            command.PickupLatitude,
            command.PickupLongitude,
            command.DropoffLatitude,
            command.DropoffLongitude,
            cancellationToken
        );

        if (fare.Amount < 0)
        {
            throw new AppException(TripErrors.InvalidCost);
        }

        if (command.ExpectedFare is decimal expectedFare
            && (expectedFare != fare.Amount || command.ExpectedPricingMethod != fare.PricingMethod))
        {
            throw new AppException(TripErrors.QuoteChanged);
        }

        // 3. Create Trip entity using authoritative cost
        var trip = TripEntity.Create(
            command.RiderId,
            command.PickupAddress,
            command.PickupLatitude,
            command.PickupLongitude,
            command.DropoffAddress,
            command.DropoffLatitude,
            command.DropoffLongitude,
            fare.Amount,
            command.AutoConfirmQuote,
            fare.PricingMethod
        );

        await _tripRepository.AddAsync(trip, cancellationToken);
        await _tripRepository.SaveChangesAsync(cancellationToken);

        var dispatchPending = false;
        if (command.AutoConfirmQuote)
        {
            try
            {
                await _matchingClient.StartMatchingAsync(trip.Id, cancellationToken);
                await _tripRepository.ReloadAsync(trip, cancellationToken);
            }
            catch (AppException exception) when (exception.Error == TripErrors.MatchingPricingUnavailable)
            {
                // Keep the saved trip ID available for a retry via confirm-quote.
                dispatchPending = true;
            }
        }

        return new CreateTripResult(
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
            fare.PricingMethod
        );
    }
}
