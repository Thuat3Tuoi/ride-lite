using System.Data;
using BuildingBlocks.SharedKernel.Exceptions;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using Payment.Application.Abstractions.Data;
using Payment.Domain.Entities;
using Payment.Domain.Enumerators;
using Payment.Domain.Errors;
using Payment.Infrastructure.Data.DataContext;

namespace Payment.Infrastructure.Data.Repositories;

public sealed class RefundRepository : IRefundRepository
{
    private readonly ApplicationDbContext _context;

    public RefundRepository(ApplicationDbContext context)
    {
        _context = context;
    }

    public async Task<Refund?> GetByIdAsync(
        long id,
        CancellationToken cancellationToken = default)
    {
        return await _context.Refunds
            .Include(r => r.Payment)
            .FirstOrDefaultAsync(r => r.Id == id, cancellationToken);
    }

    public async Task<IReadOnlyList<Refund>> GetByPaymentIdAsync(
        long paymentId,
        CancellationToken cancellationToken = default)
    {
        return await _context.Refunds
            .Where(r => r.PaymentId == paymentId)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<Refund?> GetByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        return await _context.Refunds
            .FirstOrDefaultAsync(r => r.IdempotencyKey == idempotencyKey, cancellationToken);
    }

    public async Task<bool> ExistsByIdempotencyKeyAsync(
        string idempotencyKey,
        CancellationToken cancellationToken = default)
    {
        return await _context.Refunds.AnyAsync(
            r => r.IdempotencyKey == idempotencyKey,
            cancellationToken
        );
    }

    public async Task CreateAsync(
        Refund refund,
        CancellationToken cancellationToken = default)
    {
        try
        {
            // Check and reserve the refundable balance in the same transaction.
            await using var transaction = _context.Database.CurrentTransaction is null
                ? await _context.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken)
                : null;

            var payment = await _context.Payments.AsNoTracking()
                .SingleOrDefaultAsync(p => p.Id == refund.PaymentId, cancellationToken)
                ?? throw new AppException(PaymentErrors.NotFound);

            if (payment.Status != PaymentStatus.Succeeded)
            {
                throw new AppException(PaymentErrors.PaymentNotRefundable);
            }

            var reserved = await _context.Refunds
                .Where(r => r.PaymentId == refund.PaymentId && r.Status != RefundStatus.Failed)
                .SumAsync(r => r.Amount, cancellationToken);

            if (refund.Amount > payment.Amount - reserved)
            {
                throw new AppException(PaymentErrors.RefundAmountExceedsBalance);
            }

            _context.Refunds.Add(refund);
            await _context.SaveChangesAsync(cancellationToken);
            if (transaction is not null)
            {
                await transaction.CommitAsync(cancellationToken);
            }
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_refunds_IdempotencyKey" })
        {
            throw new AppException(PaymentErrors.DuplicateRefundIdempotencyKey);
        }
        catch (DbUpdateException exception) when (exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.SerializationFailure })
        {
            throw new AppException(PaymentErrors.RefundConcurrentUpdate);
        }
        catch (PostgresException exception) when (exception.SqlState == PostgresErrorCodes.SerializationFailure)
        {
            throw new AppException(PaymentErrors.RefundConcurrentUpdate);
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
            throw new AppException(PaymentErrors.InvalidRefundState);
        }
    }

    public async Task SaveFailureAsync(Refund refund, CancellationToken cancellationToken = default)
    {
        await using var transaction = await _context.Database.BeginTransactionAsync(cancellationToken);
        var payment = await CompensationRefunds.LockPaymentAsync(_context, refund.PaymentId, cancellationToken);
        await SaveChangesAsync(cancellationToken);
        await CompensationRefunds.RecordResultAsync(_context, payment, refund, cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    public async Task SaveSettlementAsync(Refund refund, CancellationToken cancellationToken = default)
    {
        await using var transaction = _context.Database.CurrentTransaction is null
            ? await _context.Database.BeginTransactionAsync(cancellationToken)
            : null;
        var payment = await CompensationRefunds.LockPaymentAsync(_context, refund.PaymentId, cancellationToken);
        var reference = LedgerEntry.PaymentReference(refund.PaymentId);
        var collection = await _context.LedgerEntries.SingleOrDefaultAsync(
            entry => entry.EntryRef == reference, cancellationToken)
            ?? throw new AppException(PaymentErrors.LedgerEntryNotFound);

        var receipt = refund.ProviderRefundId;
        var source = refund.ConfirmationSource;
        bool settled;
        try
        {
            settled = await _context.TrySaveSettlementAsync(refund, LedgerEntry.CreateRefundEntry(refund, collection),
                current => current.Status == RefundStatus.Succeeded && current.ProviderRefundId == receipt
                    && current.ConfirmationSource == source, cancellationToken);
        }
        catch (DbUpdateException) when (source == RefundConfirmationSource.OperatorSettlementReceipt)
        {
            if (await _context.Refunds.AnyAsync(row => row.Id != refund.Id && row.ConfirmationSource == source
                    && row.ProviderRefundId == receipt, cancellationToken))
            {
                throw new AppException(PaymentErrors.RefundReceiptAlreadyUsed);
            }
            throw;
        }
        if (!settled)
        {
            throw new AppException(PaymentErrors.InvalidRefundState);
        }

        await CompensationRefunds.RecordResultAsync(_context, payment, refund, cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }
    }
}

