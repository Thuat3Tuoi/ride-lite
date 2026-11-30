using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Payment.Commands.CancelPayment;

public sealed class CancelPaymentHandler : ICommandHandler<CancelPaymentCommand, CancelPaymentResult>
{
    private readonly IPaymentRepository _paymentRepository;

    public CancelPaymentHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    public async Task<CancelPaymentResult> HandleAsync(
        CancelPaymentCommand command,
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

        if (payment.InvoiceNumber is not null || payment.TransferCode is not null
            || payment.Status is PaymentStatus.Succeeded or PaymentStatus.Failed)
        {
            throw new AppException(PaymentErrors.InvalidCheckoutState);
        }

        if (payment.Status != PaymentStatus.Canceled)
        {
            payment.Cancel();
            await _paymentRepository.SaveChangesAsync(cancellationToken);
        }

        return new CancelPaymentResult(
            payment.Id,
            payment.Status.ToString(),
            payment.UpdatedAt
        );
    }
}
