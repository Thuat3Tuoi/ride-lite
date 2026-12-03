using BuildingBlocks.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Payment.Application.Abstractions.Data;
using Payment.Domain.Entities;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using Payment.Infrastructure.Data.DataContext;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Infrastructure.Data.Repositories;

public sealed class PaymentRepository : IPaymentRepository
{
    private readonly ApplicationDbContext _context;

    public PaymentRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<PaymentEntity?> GetByIdAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Payments
            .Include(p => p.Refunds)
            .FirstOrDefaultAsync(p => p.Id == id, cancellationToken);
    }

    public async Task<PaymentEntity?> GetByTripIdAsync(
        long tripId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Payments
            .Include(p => p.Refunds)
            .OrderByDescending(p => p.Id)
            .FirstOrDefaultAsync(p => p.TripId == tripId, cancellationToken);
    }

    public async Task<PaymentEntity?> GetByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        return await _context.Payments
            .FirstOrDefaultAsync(p => p.IdempotencyKey == idempotencyKey, cancellationToken);
    }

    public async Task<bool> ExistsByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        return await _context.Payments.AnyAsync(
            p => p.IdempotencyKey == idempotencyKey,
            cancellationToken
        );
    }

    public Task<PaymentEntity?> GetByInvoiceNumberAsync(
        string invoiceNumber,
        CancellationToken cancellationToken = default)
    {
        return _context.Payments
            .SingleOrDefaultAsync(
                payment => payment.IsTripCheckout && payment.InvoiceNumber == invoiceNumber,
                cancellationToken);
    }

    public Task<PaymentEntity?> GetBySePayVirtualAccountAsync(
        Guid bankAccountId, string virtualAccount, CancellationToken cancellationToken) =>
        _context.Payments.SingleOrDefaultAsync(payment => payment.SePayBankAccountId == bankAccountId
            && payment.SePayVirtualAccount == virtualAccount, cancellationToken);

    public async Task<PaymentEntity?> FindTripCheckoutAsync(
        long tripId, string idempotencyKey, CancellationToken cancellationToken)
    {
        var checkouts = _context.Payments.AsNoTracking()
            .Where(payment => payment.TripId == tripId && payment.IsTripCheckout);

        var active = await checkouts.SingleOrDefaultAsync(
            payment => payment.Status == PaymentStatus.Pending || payment.Status == PaymentStatus.Processing
                || payment.Status == PaymentStatus.Succeeded, cancellationToken);
        return active ?? await checkouts.SingleOrDefaultAsync(payment => payment.IdempotencyKey == idempotencyKey,
            cancellationToken);
    }

    public async Task AddAsync(
        PaymentEntity payment,
        CancellationToken cancellationToken = default)
    {
        await _context.Payments.AddAsync(
            payment,
            cancellationToken
        );
    }

    public async Task SaveSettlementAsync(PaymentEntity payment, CancellationToken cancellationToken = default)
    {
        var receipt = payment.ProviderTransactionId;
        var gatewayToken = payment.GatewayToken;
        var providerOrderId = payment.ProviderOrderId;
        var transactionRecordId = payment.ProviderTransactionRecordId;

        try
        {
            var settled = await _context.TrySaveSettlementAsync(payment, LedgerEntry.CreatePaymentEntry(payment),
                current => current.Status == PaymentStatus.Succeeded
                    && current.ProviderTransactionId == receipt && current.GatewayToken == gatewayToken
                    && current.ProviderOrderId == providerOrderId
                    && current.ProviderTransactionRecordId == transactionRecordId,
                cancellationToken, payment.IsTripCheckout ? new TripPaymentSync(payment) : null);
            if (!settled)
            {
                throw new AppException(PaymentErrors.InvalidCheckoutState);
            }
        }
        catch (DbUpdateException exception) when (IsCheckoutUniqueViolation(exception))
        {
            throw new AppException(PaymentErrors.AlreadyExists);
        }
    }

    public async Task SaveChangesAsync(
        CancellationToken cancellationToken = default)
    {
        try
        {
            await _context.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw new AppException(PaymentErrors.InvalidCheckoutState);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_payments_IdempotencyKey" })
        {
            throw new AppException(PaymentErrors.DuplicateIdempotencyKey);
        }
        catch (DbUpdateException exception) when (IsCheckoutUniqueViolation(exception))
        {
            throw new AppException(PaymentErrors.AlreadyExists);
        }
    }

    private static bool IsCheckoutUniqueViolation(DbUpdateException exception)
        => exception.InnerException is PostgresException
        {
            SqlState: PostgresErrorCodes.UniqueViolation,
            ConstraintName: "IX_payments_TripId_ActiveCheckout" or "IX_payments_SePayGatewayTransactionId"
                or "IX_payments_ProviderTransactionRecordId"
        };
}

