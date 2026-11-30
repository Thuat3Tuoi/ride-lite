using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Payment.Commands.ProcessPayment;

public sealed class ProcessPaymentHandler : ICommandHandler<ProcessPaymentCommand, ProcessPaymentResult>
{
    private readonly IPaymentRepository _paymentRepository;

    public ProcessPaymentHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    public async Task<ProcessPaymentResult> HandleAsync(
        ProcessPaymentCommand command,
        CancellationToken cancellationToken = default)
    {
        var payment = await _paymentRepository.GetByIdAsync(
            command.PaymentId,
            cancellationToken
        );

        if (payment is null)
        {
            throw new AppException(PaymentErrors.NotFound);
        }

        if (payment.Status != PaymentStatus.Pending)
        {
            throw new AppException(PaymentErrors.InvalidCheckoutState);
        }

        payment.MarkProcessing();

        await _paymentRepository.SaveChangesAsync(cancellationToken);

        return new ProcessPaymentResult(
            payment.Id,
            payment.Status.ToString(),
            payment.UpdatedAt
        );
    }
}
