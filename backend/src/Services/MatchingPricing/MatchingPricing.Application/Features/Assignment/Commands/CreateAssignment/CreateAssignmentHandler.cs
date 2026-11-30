using BuildingBlocks.SharedKernel.Exceptions;
using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Domain.Entities;
using MatchingPricing.Domain.Enumerators;
using MatchingPricing.Domain.Errors;

namespace MatchingPricing.Application.Features.Assignment.Commands.CreateAssignment;

public sealed class CreateAssignmentHandler : ICommandHandler<CreateAssignmentCommand, CreateAssignmentResult>
{
    private readonly IDriverAssignmentRepository _assignmentRepository;
    private readonly IDriverRepository _driverRepository;
    private readonly IDispatchTripClient _tripClient;

    public CreateAssignmentHandler(
        IDriverAssignmentRepository assignmentRepository,
        IDriverRepository driverRepository,
        IDispatchTripClient tripClient)
    {
        _assignmentRepository = assignmentRepository;
        _driverRepository = driverRepository;
        _tripClient = tripClient;
    }

    public Task<CreateAssignmentResult> HandleAsync(
        CreateAssignmentCommand command,
        CancellationToken cancellationToken = default)
    {
        return _assignmentRepository.InTripTransactionAsync(
            command.TripId,
            () => CreateAsync(command, cancellationToken),
            cancellationToken);
    }

    private async Task<CreateAssignmentResult> CreateAsync(
        CreateAssignmentCommand command,
        CancellationToken cancellationToken)
    {
        var driver = await _driverRepository.GetByIdAsync(command.DriverId, cancellationToken);
        if (driver is null)
        {
            throw new AppException(MatchingPricingErrors.DriverNotFound);
        }

        if (driver.Status != DriverStatus.available)
        {
            throw new AppException(MatchingPricingErrors.DriverNotAvailable);
        }

        var existingAccepted = await _assignmentRepository.GetAcceptedAssignmentForTripAsync(command.TripId, cancellationToken);
        if (existingAccepted is not null)
        {
            throw new AppException(MatchingPricingErrors.TripAlreadyAssigned);
        }

        var trip = await _tripClient.GetTripAsync(command.TripId, cancellationToken);
        if (trip is not null)
        {
            if (!trip.IsSearching)
            {
                throw new AppException(MatchingPricingErrors.TripNotSearching);
            }

            var offers = await _assignmentRepository.GetByTripIdAsync(command.TripId, cancellationToken);
            if (offers.Any(offer => offer.DriverId == command.DriverId))
            {
                throw new AppException(MatchingPricingErrors.DriverAlreadyOffered);
            }
        }

        var assignment = DriverAssignment.Create(
            command.TripId,
            command.DriverId,
            command.OfferDuration
        );

        await _assignmentRepository.AddAsync(assignment, cancellationToken);
        await _assignmentRepository.SaveChangesAsync(cancellationToken);

        return new CreateAssignmentResult(
            assignment.Id,
            assignment.TripId,
            assignment.DriverId,
            assignment.Status.ToString(),
            assignment.OfferedAt,
            assignment.ExpiresAt,
            assignment.CreatedAt
        );
    }
}

