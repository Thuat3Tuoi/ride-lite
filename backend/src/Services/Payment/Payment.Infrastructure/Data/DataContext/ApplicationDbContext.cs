using Microsoft.EntityFrameworkCore;
using RideLite.Messaging;
using Npgsql;
using Payment.Domain.Entities;
using Payment.Domain.Enumerators;
using PaymentEntity = Payment.Domain.Entities.Payment;

namespace Payment.Infrastructure.Data.DataContext;

public sealed class ApplicationDbContext : EventDbContext
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options)
        : base(options)
    {
    }

    public DbSet<PaymentEntity> Payments => Set<PaymentEntity>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<LedgerEntry> LedgerEntries => Set<LedgerEntry>();
    public DbSet<TripPaymentSync> TripPaymentSyncs => Set<TripPaymentSync>();

    protected override IEnumerable<BusinessOutcome> GetBusinessOutcomes()
    {
        foreach (var entry in ChangeTracker.Entries<PaymentEntity>().Where(entry => entry.Entity.IsTripCheckout))
        {
            var status = entry.Property(row => row.Status);
            if (ChangedTo(entry, status, PaymentStatus.Succeeded))
            {
                yield return RideLiteTelemetry.PaymentSucceeded;
            }
            else if (ChangedTo(entry, status, PaymentStatus.Failed))
            {
                yield return RideLiteTelemetry.PaymentFailed;
            }
        }

        foreach (var entry in ChangeTracker.Entries<OutboxMessage>())
        {
            if (entry.State == EntityState.Added && entry.Entity.Name == RideEventNames.PaymentCheckoutRejected)
            {
                yield return RideLiteTelemetry.CheckoutRejected;
            }
        }
    }

    internal async Task<bool> TrySaveSettlementAsync<TEntity>(
        TEntity settlement,
        LedgerEntry posting,
        Func<TEntity, bool> matchesConfirmation,
        CancellationToken cancellationToken,
        TripPaymentSync? sync = null) where TEntity : class
    {
        LedgerEntries.Add(posting);
        if (sync is not null)
        {
            TripPaymentSyncs.Add(sync);
        }

        try
        {
            // EF writes the status, posting and pending Trip sync in one transaction.
            await SaveChangesAsync(cancellationToken);
            return true;
        }
        catch (DbUpdateException exception) when (exception is DbUpdateConcurrencyException
            || exception.InnerException is PostgresException
            { SqlState: PostgresErrorCodes.UniqueViolation, ConstraintName: "IX_ledger_entries_EntryRef" or "PK_trip_payment_sync" })
        {
            // An identical confirmation may have committed while this request was saving.
            Entry(posting).State = EntityState.Detached;
            if (sync is not null)
            {
                Entry(sync).State = EntityState.Detached;
            }
            var trackedSettlement = Entry(settlement);
            await trackedSettlement.ReloadAsync(cancellationToken);
            return trackedSettlement.State != EntityState.Detached && matchesConfirmation(settlement);
        }
    }

    protected override IEnumerable<OutboxMessage> GetEvents()
    {
        foreach (var entry in ChangeTracker.Entries<PaymentEntity>())
        {
            var payment = entry.Entity;
            if (payment.IsTripCheckout && ChangedTo(entry, entry.Property(row => row.Status), PaymentStatus.Succeeded))
            {
                yield return OutboxMessage.Create(RideEventNames.PaymentSettled, payment.TripId,
                    new PaymentSettled(payment.Id, payment.Amount));
            }
        }

        foreach (var entry in ChangeTracker.Entries<Refund>())
        {
            var refund = entry.Entity;
            if (ChangedTo(entry, entry.Property(row => row.Status), RefundStatus.Succeeded)
                && refund.Payment is { } payment
                && CompensationRefund.TryGetCompensationId(refund.IdempotencyKey, out var id))
            {
                yield return OutboxMessage.Create(RideEventNames.CompensationRefundSettled, payment.TripId,
                    new CompensationRefund(id, payment.Id, refund.Id, refund.Amount));
            }
        }
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        // Tự động tìm và áp dụng tất cả các class triển khai IEntityTypeConfiguration<T> trong assembly Infrastructure
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(ApplicationDbContext).Assembly);
    }
}

