using BuildingBlocks.SharedKernel.Exceptions;
using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Domain.Errors;

namespace MatchingPricing.Application.Features.Assignment.Commands.AcceptAssignment;

public sealed class AcceptAssignmentHandler : ICommandHandler<AcceptAssignmentCommand, AcceptAssignmentResult>
{
    private readonly IDriverAssignmentRepository _assignmentRepository;
    private readonly IDriverRepository _driverRepository;
    private readonly IDispatchTripClient _tripClient;
    private readonly AssignmentDispatch _dispatch;

    public AcceptAssignmentHandler(
        IDriverAssignmentRepository assignmentRepository,
        IDriverRepository driverRepository,
        IDispatchTripClient tripClient,
        AssignmentDispatch dispatch)
    {
        _assignmentRepository = assignmentRepository;
        _driverRepository = driverRepository;
        _tripClient = tripClient;
        _dispatch = dispatch;
    }

    public async Task<AcceptAssignmentResult> HandleAsync(
        AcceptAssignmentCommand command,
        CancellationToken cancellationToken = default)
    {
        var tripId = await _assignmentRepository.GetTripIdAsync(command.AssignmentId, cancellationToken)
            ?? throw new AppException(MatchingPricingErrors.AssignmentNotFound);

        var result = await _assignmentRepository.InTripTransactionAsync(
            tripId,
            () => AcceptAsync(command, cancellationToken),
            cancellationToken);

        return result ?? throw new AppException(MatchingPricingErrors.AssignmentExpired);
    }

    private async Task<AcceptAssignmentResult?> AcceptAsync(
        AcceptAssignmentCommand command,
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

        if (assignment.Status == AssignmentStatus.EXPIRED)
        {
            return null;
        }

        var alreadyAccepted = await _assignmentRepository.GetAcceptedAssignmentForTripAsync(assignment.TripId, cancellationToken);
        if (alreadyAccepted is not null && alreadyAccepted.Id != assignment.Id)
        {
            throw new AppException(MatchingPricingErrors.TripAlreadyAssigned);
        }

        if (assignment.Status != AssignmentStatus.OFFERED)
        {
            throw new AppException(MatchingPricingErrors.InvalidAssignmentStatusTransition);
        }

        var trip = await _tripClient.GetTripAsync(assignment.TripId, cancellationToken);
        // The Trip update may have succeeded before a previous Matching transaction rolled back.
        var alreadyAcceptedByTrip = trip?.HasAccepted(assignment.DriverId) == true;
        if (!alreadyAcceptedByTrip && assignment.IsDue(DateTimeOffset.UtcNow))
        {
            await _dispatch.ContinueAsync(assignment.TripId, trip, cancellationToken);
            return null;
        }

        if (trip is not null && !trip.IsSearching && !alreadyAcceptedByTrip)
        {
            throw new AppException(MatchingPricingErrors.TripNotSearching);
        }

        var driver = await _driverRepository.GetForUpdateAsync(assignment.DriverId, cancellationToken)
            ?? throw new AppException(MatchingPricingErrors.DriverNotFound);

        try
        {
            assignment.Accept(alreadyAcceptedByTrip);
        }
        catch (InvalidOperationException) when (assignment.Status == AssignmentStatus.EXPIRED)
        {
            await _dispatch.ContinueAsync(assignment.TripId, trip, cancellationToken);
            return null;
        }

        if (!driver.TryStartTrip(assignment.TripId))
        {
            throw new AppException(MatchingPricingErrors.DriverAvailabilityConflict);
        }

        if (trip is { IsSearching: true })
        {
            await _tripClient.AcceptDriverAsync(assignment.TripId, assignment.DriverId, cancellationToken);
        }

        // Cancel other pending offers for this trip
        var otherAssignments = await _assignmentRepository.GetByTripIdAsync(assignment.TripId, cancellationToken);
        foreach (var other in otherAssignments)
        {
            if (other.Id != assignment.Id && other.Status == AssignmentStatus.OFFERED)
            {
                other.Cancel();
            }
        }

        await _assignmentRepository.SaveChangesAsync(cancellationToken);

        return new AcceptAssignmentResult(
            assignment.Id,
            assignment.TripId,
            assignment.DriverId,
            assignment.Status.ToString(),
            assignment.RespondedAt!.Value,
            assignment.UpdatedAt
        );
    }
}

