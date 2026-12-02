using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace RideLite.Messaging;

public abstract class EventDbContext(DbContextOptions options) : DbContext(options)
{
    public DbSet<OutboxMessage> Outbox => Set<OutboxMessage>();
    public DbSet<InboxMessage> Inbox => Set<InboxMessage>();

    protected abstract IEnumerable<OutboxMessage> GetEvents();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var messages = AddEvents();
        try
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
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
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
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
}
