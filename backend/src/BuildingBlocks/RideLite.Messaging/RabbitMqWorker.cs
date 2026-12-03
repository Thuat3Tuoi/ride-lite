using System.Data;
using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace RideLite.Messaging;

internal sealed class RabbitMqWorker<TContext>(
    IServiceScopeFactory scopes, ConnectionFactory factory, string queue, ILogger<RabbitMqWorker<TContext>> logger)
    : BackgroundService where TContext : EventDbContext
{
    public const string Exchange = "ridelite.events";
    private static readonly (string Queue, string[] Bindings)[] Queues =
    [
        ("ridelite.trip", [RideEventNames.TripAccepted, RideEventNames.PaymentSettled,
            RideEventNames.PaymentCheckoutOpened, RideEventNames.PaymentCheckoutRejected,
            RideEventNames.CompensationRefundOpened, RideEventNames.CompensationRefundSettled,
            RideEventNames.CompensationRefundFailed]),
        ("ridelite.matching", [RideEventNames.RideCompleted, RideEventNames.RideCancelled]),
        ("ridelite.payment", [RideEventNames.TripPaymentRequested, RideEventNames.CompensationRequested])
    ];

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await using var connection = await factory.CreateConnectionAsync(stoppingToken);
                await using var publisher = await connection.CreateChannelAsync(
                    new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
                    stoppingToken);
                await using var consumer = await connection.CreateChannelAsync(cancellationToken: stoppingToken);
                await DeclareTopologyAsync(publisher, stoppingToken);

                while (connection.IsOpen && publisher.IsOpen && consumer.IsOpen)
                {
                    var published = await PublishNextAsync(publisher, stoppingToken);
                    var received = await ConsumeNextAsync(consumer, publisher, stoppingToken);
                    if (!published && !received)
                    {
                        await Task.Delay(TimeSpan.FromSeconds(1), stoppingToken);
                    }
                }
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception exception)
            {
                logger.LogWarning("RabbitMQ worker {Queue} will reconnect after {ErrorType}", queue, exception.GetType().Name);
            }

            await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
        }
    }

    private static async Task DeclareTopologyAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, cancellationToken: cancellationToken);
        foreach (var (name, bindings) in Queues)
        {
            await channel.QueueDeclareAsync(name, durable: true, exclusive: false, autoDelete: false,
                cancellationToken: cancellationToken);
            await channel.QueueDeclareAsync(name + ".dead", durable: true, exclusive: false, autoDelete: false,
                cancellationToken: cancellationToken);
            foreach (var key in bindings)
            {
                await channel.QueueBindAsync(name, Exchange, key, cancellationToken: cancellationToken);
            }
        }
    }

    private async Task<bool> PublishNextAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var pending = await db.Outbox.FromSqlRaw("""
            SELECT * FROM event_outbox WHERE "PublishedAt" IS NULL
            ORDER BY "CreatedAt", "Id" LIMIT 1 FOR UPDATE SKIP LOCKED
            """).ToListAsync(cancellationToken);
        var message = pending.SingleOrDefault();
        if (message is null)
        {
            return false;
        }

        using var activity = RideLiteTelemetry.StartMessage(message, "publish", ActivityKind.Producer);
        var properties = new BasicProperties
        {
            Persistent = true,
            ContentType = "application/json",
            MessageId = message.Id.ToString(),
            Type = message.Name,
            Headers = new Dictionary<string, object?>
            {
                ["traceparent"] = activity?.Id ?? message.TraceParent,
                ["tracestate"] = activity?.TraceStateString ?? message.TraceState
            }
        };

        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        await channel.BasicPublishAsync(Exchange, message.Name, mandatory: true, properties,
            JsonSerializer.SerializeToUtf8Bytes(message), deadline.Token);

        message.PublishedAt = DateTimeOffset.UtcNow;
        await db.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Published {EventName} message {MessageId} for trip {TripId}",
            message.Name, message.Id, message.TripId);
        return true;
    }

    private async Task<bool> ConsumeNextAsync(IChannel channel, IChannel publisher, CancellationToken cancellationToken)
    {
        var delivery = await channel.BasicGetAsync(queue, autoAck: false, cancellationToken);
        if (delivery is null)
        {
            return false;
        }

        for (var attempt = 1; ; attempt++)
        {
            using var timeout = new CancellationTokenSource(EventRetryPolicy.AttemptTimeout);
            using var attemptToken = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, timeout.Token);
            try
            {
                await ProcessAsync(delivery, attemptToken.Token);
            }
            catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
            {
                var messageId = Guid.TryParse(delivery.BasicProperties.MessageId, out var id) ? id : (Guid?)null;
                var transient = EventRetryPolicy.IsTransient(exception, timeout.IsCancellationRequested);
                if (transient && attempt < EventRetryPolicy.MaxAttempts)
                {
                    var delay = EventRetryPolicy.GetDelay(attempt);
                    logger.LogWarning(
                        "Event {MessageId} on {Queue} failed attempt {Attempt}: {ErrorType}. Retrying in {DelayMs} ms",
                        messageId, queue, attempt, exception.GetType().Name, delay.TotalMilliseconds);
                    await Task.Delay(delay, cancellationToken);
                    continue;
                }

                var failure = transient ? "retry-exhausted" : "permanent";
                await PublishDeadLetterAsync(publisher, delivery, attempt, failure, cancellationToken);
                logger.LogWarning(
                    "Event {MessageId} on {Queue} went to the dead-letter queue after {Attempt} attempt(s): {Failure} ({ErrorType})",
                    messageId, queue, attempt, failure, exception.GetType().Name);
            }

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
            return true;
        }
    }

    private async Task PublishDeadLetterAsync(IChannel channel, BasicGetResult delivery, int attempts,
        string failure, CancellationToken cancellationToken)
    {
        // Confirm the durable DLQ copy before acknowledging the original.
        var dead = new BasicProperties
        {
            Persistent = true,
            ContentType = delivery.BasicProperties.ContentType,
            MessageId = delivery.BasicProperties.MessageId,
            Type = delivery.BasicProperties.Type,
            Headers = new Dictionary<string, object?>
            {
                ["x-ridelite-attempts"] = attempts,
                ["x-ridelite-failure"] = failure
            }
        };
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(TimeSpan.FromSeconds(5));
        await channel.BasicPublishAsync("", queue + ".dead", mandatory: true, dead, delivery.Body, deadline.Token);
    }

    private async Task ProcessAsync(BasicGetResult delivery, CancellationToken cancellationToken)
    {
        var message = JsonSerializer.Deserialize<OutboxMessage>(delivery.Body.Span);
        if (message is null || message.Id == Guid.Empty || message.TripId <= 0
            || message.Name != delivery.RoutingKey || !Guid.TryParse(delivery.BasicProperties.MessageId, out var id)
            || message.Id != id)
        {
            throw new JsonException("Invalid event envelope.");
        }

        using var activity = RideLiteTelemetry.StartMessage(message, "consume", ActivityKind.Consumer,
            Header(delivery, "traceparent"), Header(delivery, "tracestate"));
        await using var scope = scopes.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<TContext>();
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.Serializable, cancellationToken);
        var inserted = await db.Database.ExecuteSqlInterpolatedAsync($"""
            INSERT INTO event_inbox ("Id", "Name", "TripId", "ProcessedAt")
            VALUES ({message.Id}, {message.Name}, {message.TripId}, {DateTimeOffset.UtcNow})
            ON CONFLICT ("Id") DO NOTHING
            """, cancellationToken);

        if (inserted != 0)
        {
            var handler = scope.ServiceProvider.GetRequiredService<IRideEventHandler>();
            await handler.HandleAsync(message, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
        }

        await transaction.CommitAsync(cancellationToken);
        logger.LogInformation("Handled {EventName} message {MessageId} for trip {TripId} with duplicate={Duplicate}",
            message.Name, message.Id, message.TripId, inserted == 0);
    }

    private static string? Header(BasicGetResult delivery, string name) =>
        delivery.BasicProperties.Headers?.TryGetValue(name, out var value) == true && value is byte[] bytes
            ? Encoding.UTF8.GetString(bytes) : null;
}

public static class RabbitMqRegistration
{
    public static IServiceCollection AddRideLiteMessaging<TContext, THandler>(
        this IServiceCollection services, IConfiguration configuration, string queue)
        where TContext : EventDbContext
        where THandler : class, IRideEventHandler
    {
        var host = configuration["RabbitMq:Host"];
        if (string.IsNullOrWhiteSpace(host))
        {
            return services;
        }

        var factory = new ConnectionFactory
        {
            HostName = host,
            Port = configuration.GetValue("RabbitMq:Port", AmqpTcpEndpoint.UseDefaultPort),
            UserName = configuration["RabbitMq:Username"] ?? throw new InvalidOperationException("RabbitMQ username is required."),
            Password = configuration["RabbitMq:Password"] ?? throw new InvalidOperationException("RabbitMQ password is required."),
            AutomaticRecoveryEnabled = false,
            RequestedConnectionTimeout = TimeSpan.FromSeconds(5)
        };
        services.AddScoped<IRideEventHandler, THandler>();
        services.AddHostedService(provider =>
            new RabbitMqWorker<TContext>(provider.GetRequiredService<IServiceScopeFactory>(), factory, queue,
                provider.GetRequiredService<ILogger<RabbitMqWorker<TContext>>>()));
        return services;
    }
}
