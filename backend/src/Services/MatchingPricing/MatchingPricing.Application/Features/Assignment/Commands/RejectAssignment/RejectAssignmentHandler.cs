using BuildingBlocks.SharedKernel.Exceptions;
using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Domain.Errors;

namespace MatchingPricing.Application.Features.Assignment.Commands.RejectAssignment;

public sealed class RejectAssignmentHandler : ICommandHandler<RejectAssignmentCommand, RejectAssignmentResult>
{
    private readonly IDriverAssignmentRepository _assignmentRepository;
    private readonly IDispatchTripClient _tripClient;
    private readonly AssignmentDispatch _dispatch;

    public RejectAssignmentHandler(
        IDriverAssignmentRepository assignmentRepository,
        IDispatchTripClient tripClient,
        AssignmentDispatch dispatch)
    {
        _assignmentRepository = assignmentRepository;
        _tripClient = tripClient;
        _dispatch = dispatch;
    }

    public async Task<RejectAssignmentResult> HandleAsync(
        RejectAssignmentCommand command,
        CancellationToken cancellationToken = default)
    {
        var tripId = await _assignmentRepository.GetTripIdAsync(command.AssignmentId, cancellationToken)
            ?? throw new AppException(MatchingPricingErrors.AssignmentNotFound);

        var result = await _assignmentRepository.InTripTransactionAsync(
            tripId,
            () => RejectAsync(command, cancellationToken),
            cancellationToken);

        return result ?? throw new AppException(MatchingPricingErrors.AssignmentExpired);
    }

    private async Task<RejectAssignmentResult?> RejectAsync(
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

        if (assignment.Status == AssignmentStatus.EXPIRED)
        {
            return null;
        }

        if (assignment.Status == AssignmentStatus.OFFERED)
        {
            var trip = await _tripClient.GetTripAsync(assignment.TripId, cancellationToken);
            if (trip?.HasAccepted(assignment.DriverId) == true)
            {
                throw new AppException(MatchingPricingErrors.TripNotSearching);
            }

            if (assignment.IsDue(DateTimeOffset.UtcNow))
            {
                await _dispatch.ContinueAsync(assignment.TripId, trip, cancellationToken);
                return null;
            }

            assignment.Reject();
            await _dispatch.ContinueAsync(assignment.TripId, trip, cancellationToken);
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
}

