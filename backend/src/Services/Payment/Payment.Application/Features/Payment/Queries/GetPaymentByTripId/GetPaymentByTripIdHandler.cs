using BuildingBlocks.SharedKernel.Exceptions;
using Payment.Application.Abstractions.Data;
using Payment.Application.Abstractions.Messaging;
using Payment.Domain.Errors;

namespace Payment.Application.Features.Payment.Queries.GetPaymentByTripId;

public sealed class GetPaymentByTripIdHandler : IQueryHandler<GetPaymentByTripIdQuery, GetPaymentByTripIdResult>
{
    private readonly IPaymentRepository _paymentRepository;

    public GetPaymentByTripIdHandler(IPaymentRepository paymentRepository)
    {
        _paymentRepository = paymentRepository;
    }

    public async Task<GetPaymentByTripIdResult> HandleAsync(
        GetPaymentByTripIdQuery query,
        CancellationToken cancellationToken = default)
    {
        var payment = await _paymentRepository.GetByTripIdAsync(
            query.TripId,
            cancellationToken
        );

        if (payment is null)
        {
            throw new AppException(PaymentErrors.NotFound);
        }

        return new GetPaymentByTripIdResult(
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
