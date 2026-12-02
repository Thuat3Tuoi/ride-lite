using BuildingBlocks.SharedKernel.Exceptions;
using MatchingPricing.Application.Abstractions.Data;
using MatchingPricing.Application.Abstractions.Messaging;
using MatchingPricing.Domain.Errors;

namespace MatchingPricing.Application.Features.Driver.Commands.UpdateDriverStatus;

public sealed class UpdateDriverStatusHandler : ICommandHandler<UpdateDriverStatusCommand, UpdateDriverStatusResult>
{
    private readonly IDriverRepository _driverRepository;

    public UpdateDriverStatusHandler(IDriverRepository driverRepository)
    {
        _driverRepository = driverRepository;
    }

    public async Task<UpdateDriverStatusResult> HandleAsync(
        UpdateDriverStatusCommand command,
        CancellationToken cancellationToken = default)
    {
        var driver = await _driverRepository.GetByIdAsync(command.DriverId, cancellationToken);
        if (driver is null)
        {
            throw new AppException(MatchingPricingErrors.DriverNotFound);
        }

        try
        {
            driver.SetStatus(command.Status);
        }
        catch (InvalidOperationException)
        {
            throw new AppException(MatchingPricingErrors.DriverAvailabilityConflict);
        }
        await _driverRepository.SaveChangesAsync(cancellationToken);

        return new UpdateDriverStatusResult(
            driver.Id,
            driver.Status.ToString(),
            driver.UpdatedAt
        );
    }
}

