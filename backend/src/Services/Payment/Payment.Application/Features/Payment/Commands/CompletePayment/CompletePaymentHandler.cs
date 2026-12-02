using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Payment.Commands.CompletePayment;

public sealed class CompletePaymentHandler : ICommandHandler<CompletePaymentCommand, CompletePaymentResult>
{
    private readonly IPaymentRepository _paymentRepository;

    public CompletePaymentHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    public async Task<CompletePaymentResult> HandleAsync(
        CompletePaymentCommand command,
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

        if (payment.IsTripCheckout || payment.TransferCode is not null
            || PaymentMethodCodes.IsSupported(payment.PaymentMethod) || payment.ProviderCode == PaymentMethodCodes.SePayProvider)
        {
            throw new AppException(PaymentErrors.CheckoutConfirmationRequired);
        }

        if (payment.Status is PaymentStatus.Pending or PaymentStatus.Processing)
        {
            payment.MarkSucceeded(command.ProviderTransactionId, command.GatewayToken);
            await _paymentRepository.SaveSettlementAsync(payment, cancellationToken);
        }
        else if (payment.Status != PaymentStatus.Succeeded
            || payment.ProviderTransactionId != command.ProviderTransactionId.Trim()
            || payment.GatewayToken != command.GatewayToken)
        {
            throw new AppException(PaymentErrors.InvalidCheckoutState);
        }

        return new CompletePaymentResult(
            payment.Id,
            payment.Status.ToString(),
            payment.ProviderTransactionId!,
            payment.GatewayToken,
            payment.PaidAt,
            payment.UpdatedAt
        );
    }
}
