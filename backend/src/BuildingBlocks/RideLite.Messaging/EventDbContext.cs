using System.Data.Common;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace RideLite.Messaging;

public abstract class EventDbContext(DbContextOptions options) : DbContext(options)
{
    private static readonly OutcomeTransactionInterceptor OutcomeInterceptor = new();
    private List<BusinessOutcome>? _pendingOutcomes;
    private Guid? _outcomeTransactionId;

    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();

    protected abstract IEnumerable<OutboxMessage> GetEvents();
    protected virtual IEnumerable<BusinessOutcome> GetBusinessOutcomes() => [];

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var messages = AddEvents();
        try
        {
            var outcomes = GetBusinessOutcomes().ToArray();
            var saved = base.SaveChanges(acceptAllChangesOnSuccess);
            TrackSavedOutcomes(outcomes);
            return saved;
        }
        catch
        {
            DetachEvents(messages);
            throw;
        }
    }

    public override async Task<int> SaveChangesAsync(
        bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var messages = AddEvents();
        try
        {
            var outcomes = GetBusinessOutcomes().ToArray();
            var saved = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
            TrackSavedOutcomes(outcomes);
            return saved;
        }
        catch
        {
            DetachEvents(messages);
            throw;
        }
    }

    protected static bool ChangedTo<TEntity, T>(
        EntityEntry<TEntity> entity, PropertyEntry<TEntity, T> property, T value) where TEntity : class =>
        entity.State == EntityState.Modified && property.IsModified
        && EqualityComparer<T>.Default.Equals(property.CurrentValue, value)
        && !EqualityComparer<T>.Default.Equals(property.OriginalValue, value);

    protected override void OnConfiguring(DbContextOptionsBuilder optionsBuilder)
    {
        base.OnConfiguring(optionsBuilder);
        optionsBuilder.AddInterceptors(OutcomeInterceptor);
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        var outbox = modelBuilder.Entity<OutboxMessage>();
        outbox.ToTable("event_outbox");
        outbox.HasKey(message => message.Id);
        outbox.Property(message => message.Id).ValueGeneratedNever();
        outbox.HasIndex(message => new { message.CreatedAt, message.Id }).HasFilter("\"PublishedAt\" IS NULL");

        var inbox = modelBuilder.Entity<InboxMessage>();
        inbox.ToTable("event_inbox");
        inbox.HasKey(message => message.Id);
        inbox.Property(message => message.Id).ValueGeneratedNever();
    }

    private OutboxMessage[] AddEvents()
    {
        var messages = GetEvents().ToArray();
        Outbox.AddRange(messages);
        return messages;
    }

    private void DetachEvents(OutboxMessage[] messages)
    {
        foreach (var message in messages)
        {
            Entry(message).State = EntityState.Detached;
        }
    }

    private void TrackSavedOutcomes(BusinessOutcome[] outcomes)
    {
        if (outcomes.Length == 0)
        {
            return;
        }

        // An explicit transaction can span multiple saves and still roll back, including RabbitMQ consumption.
        if (Database.CurrentTransaction is { } transaction)
        {
            if (_outcomeTransactionId != transaction.TransactionId)
            {
                _outcomeTransactionId = transaction.TransactionId;
                _pendingOutcomes = [];
            }

            _pendingOutcomes!.AddRange(outcomes);
            return;
        }

        foreach (var outcome in outcomes)
        {
            outcome.Record();
        }
    }

    private void FinishOutcomes(Guid transactionId, bool committed)
    {
        if (_outcomeTransactionId != transactionId)
        {
            return;
        }

        var outcomes = _pendingOutcomes!;
        _pendingOutcomes = null;
        _outcomeTransactionId = null;
        if (committed)
        {
            foreach (var outcome in outcomes)
            {
                outcome.Record();
            }
        }
    }

    private sealed class OutcomeTransactionInterceptor : DbTransactionInterceptor
    {
        public override void TransactionCommitted(DbTransaction transaction, TransactionEndEventData eventData) =>
            Finish(eventData, committed: true);

        public override Task TransactionCommittedAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            Finish(eventData, committed: true);
            return Task.CompletedTask;
        }

        public override void TransactionRolledBack(DbTransaction transaction, TransactionEndEventData eventData) =>
            Finish(eventData, committed: false);

        public override Task TransactionRolledBackAsync(DbTransaction transaction, TransactionEndEventData eventData,
            CancellationToken cancellationToken = default)
        {
            Finish(eventData, committed: false);
            return Task.CompletedTask;
        }

        private static void Finish(TransactionEndEventData eventData, bool committed) =>
            (eventData.Context as EventDbContext)?.FinishOutcomes(eventData.TransactionId, committed);
    }
}
