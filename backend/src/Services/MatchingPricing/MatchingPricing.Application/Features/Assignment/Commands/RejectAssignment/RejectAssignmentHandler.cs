using BuildingBlocks.SharedKernel.Exceptions;
using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Domain.Entities;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Domain.Errors;

namespace MatchingPricing.Application.Features.Assignment.Commands.RejectAssignment;

public sealed class RejectAssignmentHandler : ICommandHandler<RejectAssignmentCommand, RejectAssignmentResult>
{
    private readonly IDriverAssignmentRepository _assignmentRepository;
    private readonly IDriverRepository _driverRepository;
    private readonly IDispatchTripClient _tripClient;
    private readonly DriverMatchingOptions _options;

    public RejectAssignmentHandler(
        IDriverAssignmentRepository assignmentRepository,
        IDriverRepository driverRepository,
        IDispatchTripClient tripClient,
        DriverMatchingOptions options)
    {
        _assignmentRepository = assignmentRepository;
        _driverRepository = driverRepository;
        _tripClient = tripClient;
        _options = options;
    }

    public async Task<RejectAssignmentResult> HandleAsync(
        RejectAssignmentCommand command,
        CancellationToken cancellationToken = default)
    {
        var tripId = await _assignmentRepository.GetTripIdAsync(command.AssignmentId, cancellationToken)
            ?? throw new AppException(MatchingPricingErrors.AssignmentNotFound);

        return await _assignmentRepository.InTripTransactionAsync(
            tripId,
            () => RejectAsync(command, cancellationToken),
            cancellationToken);
    }

    private async Task<RejectAssignmentResult> RejectAsync(
        RejectAssignmentCommand command,
        CancellationToken cancellationToken)
    {
        var assignment = await _assignmentRepository.GetByIdAsync(command.AssignmentId, cancellationToken);
        if (assignment is null)
        {
            throw new AppException(MatchingPricingErrors.AssignmentNotFound);
        }

        if (assignment.DriverId != command.DriverId)
        {
            throw new AppException(MatchingPricingErrors.DriverMismatch);
        }

        if (assignment.Status == AssignmentStatus.OFFERED)
        {
            var trip = await _tripClient.GetTripAsync(assignment.TripId, cancellationToken);
            if (trip is { Status: "DRIVER_ACCEPTED" } && trip.DriverId == assignment.DriverId)
            {
                throw new AppException(MatchingPricingErrors.TripNotSearching);
            }

            assignment.Reject();
            await ContinueMatchingAsync(assignment, trip, cancellationToken);
            await _assignmentRepository.SaveChangesAsync(cancellationToken);
        }
        else if (assignment.Status != AssignmentStatus.REJECTED)
        {
            throw new AppException(MatchingPricingErrors.InvalidAssignmentStatusTransition);
        }

        return new RejectAssignmentResult(
            assignment.Id,
            assignment.TripId,
            assignment.DriverId,
            assignment.Status.ToString(),
            assignment.RespondedAt!.Value,
            assignment.UpdatedAt
        );
    }

    private async Task ContinueMatchingAsync(
        DriverAssignment rejected,
        DispatchTrip? trip,
        CancellationToken cancellationToken)
    {
        if (trip is null)
        {
            return;
        }

        var offers = await _assignmentRepository.GetByTripIdAsync(rejected.TripId, cancellationToken);
        var pending = offers.Where(offer => offer.Status == AssignmentStatus.OFFERED).ToList();
        if (!trip.IsSearching)
        {
            foreach (var offer in pending)
            {
                offer.Cancel();
            }

            return;
        }

        if (offers.Any(offer => offer.Status == AssignmentStatus.ACCEPTED))
        {
            return;
        }

        if (offers.Count(offer => offer.Status == AssignmentStatus.REJECTED) <= _options.MaxRetries)
        {
            var now = DateTimeOffset.UtcNow;
            foreach (var offer in pending.Where(offer => offer.ExpiresAt <= now))
            {
                offer.Expire();
            }

            if (pending.Any(offer => offer.Status == AssignmentStatus.OFFERED))
            {
                return;
            }

            var offeredDrivers = offers.Select(offer => offer.DriverId).ToHashSet();
            var candidates = await _driverRepository.GetAvailableNearbyDriversAsync(
                trip.PickupLatitude,
                trip.PickupLongitude,
                limit: offeredDrivers.Count + 1,
                cancellationToken: cancellationToken);
            var nextDriver = candidates.FirstOrDefault(driver => !offeredDrivers.Contains(driver.Id));
            if (nextDriver is not null)
            {
                var nextOffer = DriverAssignment.Create(
                    rejected.TripId,
                    nextDriver.Id,
                    rejected.ExpiresAt - rejected.OfferedAt);
                await _assignmentRepository.AddAsync(nextOffer, cancellationToken);
                return;
            }
        }

        foreach (var offer in pending.Where(offer => offer.Status == AssignmentStatus.OFFERED))
        {
            offer.Cancel();
        }

        await _tripClient.MarkNoDriverAsync(rejected.TripId, cancellationToken);
    }
}

