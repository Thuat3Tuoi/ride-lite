using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Payment.Queries.GetPaymentById;

public sealed class GetPaymentByIdHandler : IQueryHandler<GetPaymentByIdQuery, GetPaymentByIdResult>
{
    private readonly IPaymentRepository _paymentRepository;

    public GetPaymentByIdHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    public async Task<GetPaymentByIdResult> HandleAsync(
        GetPaymentByIdQuery query,
        CancellationToken cancellationToken = default)
    {
        var payment = await _paymentRepository.GetByIdAsync(
            query.Id,
            cancellationToken
        );

        if (payment is null)
        {
            throw new AppException(PaymentErrors.NotFound);
        }

        return new GetPaymentByIdResult(
            payment.Id,
            payment.TripId,
            payment.PaymentMethod,
            payment.ProviderCode,
            payment.ProviderTransactionId,
            payment.GatewayToken,
            payment.Amount,
            payment.IdempotencyKey,
            payment.Status.ToString(),
            payment.PaidAt,
            payment.CreatedAt,
            payment.UpdatedAt,
            payment.InvoiceNumber,
            payment.ProviderOrderId,
            payment.ProviderTransactionRecordId
        );
    }
}
