using BuildingBlocks.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Payment.Application.Abstractions.Data;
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

    public async Task AddAsync(
        PaymentEntity payment,
        CancellationToken cancellationToken = default)
    {
        await _context.Payments.AddAsync(
            payment,
            cancellationToken
        );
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
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_payments_TripId_ActiveCheckout" or "IX_payments_SePayGatewayTransactionId" })
        {
            throw new AppException(PaymentErrors.AlreadyExists);
        }
    }
}

