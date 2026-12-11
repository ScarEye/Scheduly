using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using RabbitMQ.Client;

namespace Scheduly.BuildingBlocks.Messaging;

public static class RabbitEvents
{
    public const string Exchange = "scheduly.events";

    public static async Task PublishAsync(
        string uri,
        string routingKey,
        string? correlationId,
        Guid eventId,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory { Uri = new Uri(uri) };
        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        var properties = new BasicProperties
        {
            MessageId = eventId.ToString("D"),
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            Type = routingKey,
            CorrelationId = string.IsNullOrWhiteSpace(correlationId) ? null : correlationId,
        };
        await channel.BasicPublishAsync(Exchange, routingKey, mandatory: false, properties, body, cancellationToken);
    }

    public static async Task EnsureBoundAsync(string uri, string queue, IReadOnlyList<string> routingKeys, CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory { Uri = new Uri(uri) };
        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await channel.ExchangeDeclareAsync(Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        foreach (var key in routingKeys)
        {
            await channel.QueueBindAsync(queue, Exchange, key, cancellationToken: cancellationToken);
        }
    }

    public static async Task<uint> CountAsync(string uri, string queue, CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory { Uri = new Uri(uri) };
        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var declared = await channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, passive: true, cancellationToken: cancellationToken);
        return declared.MessageCount;
    }
}

public interface IIntegrationHandler
{
    Task HandleAsync(Scheduly.Contracts.V1.IntegrationEventEnvelope envelope, CancellationToken cancellationToken);
}

public sealed class RabbitMqHealthCheck(string connectionString) : Microsoft.Extensions.Diagnostics.HealthChecks.IHealthCheck
{
    public async Task<Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult> CheckHealthAsync(
        Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var factory = new ConnectionFactory
            {
                Uri = new Uri(connectionString),
                RequestedConnectionTimeout = TimeSpan.FromSeconds(2),
            };
            await using var connection = await factory.CreateConnectionAsync(cancellationToken);
            return Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Healthy();
        }
        catch (Exception exception)
        {
            return Microsoft.Extensions.Diagnostics.HealthChecks.HealthCheckResult.Unhealthy("RabbitMQ is not reachable.", exception);
        }
    }
}

public static class MessagingServiceCollectionExtensions
{
    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddOutboxDispatcher(
        this Microsoft.Extensions.DependencyInjection.IServiceCollection services,
        Microsoft.Extensions.Configuration.IConfiguration configuration)
    {
        if (!string.IsNullOrWhiteSpace(configuration.GetConnectionString("RabbitMQ")))
        {
            services.AddHostedService<OutboxDispatcher>();
        }

        return services;
    }

    public static Microsoft.Extensions.DependencyInjection.IServiceCollection AddIntegrationConsumer<THandler>(
        this Microsoft.Extensions.DependencyInjection.IServiceCollection services,
        Microsoft.Extensions.Configuration.IConfiguration configuration,
        string queue,
        IReadOnlyList<string> routingKeys)
        where THandler : class, IIntegrationHandler
    {
        if (string.IsNullOrWhiteSpace(configuration.GetConnectionString("RabbitMQ")))
        {
            return services;
        }

        services.TryAddScoped<THandler>();
        services.AddSingleton(new ConsumerPlan(queue, routingKeys));
        services.AddHostedService<IntegrationConsumer<THandler>>();
        return services;
    }
}

public sealed record ConsumerPlan(string Queue, IReadOnlyList<string> RoutingKeys);

public static class IntegrationAttempt
{
    private static readonly AsyncLocal<int> Value = new();

    public static int Current => Value.Value;

    public static void Set(int completedAttempts) => Value.Value = completedAttempts;
}

public sealed class IntegrationConsumer<THandler>(
    Microsoft.Extensions.Configuration.IConfiguration configuration,
    IServiceScopeFactory scopes,
    ConsumerPlan plan,
    Microsoft.Extensions.Logging.ILogger<IntegrationConsumer<THandler>> logger) : Microsoft.Extensions.Hosting.BackgroundService
    where THandler : class, IIntegrationHandler
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var rabbit = configuration.GetConnectionString("RabbitMQ");
        if (string.IsNullOrWhiteSpace(rabbit))
        {
            return;
        }

        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await ConsumeAsync(rabbit, stoppingToken);
            }
            catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
            {
                break;
            }
            catch (Exception exception)
            {
                logger.LogWarning(exception, "Integration consumer {Queue} will reconnect.", plan.Queue);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), stoppingToken);
                }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
                {
                    break;
                }
            }
        }
    }

    private async Task ConsumeAsync(string rabbit, CancellationToken cancellationToken)
    {
        var factory = new ConnectionFactory { Uri = new Uri(rabbit) };
        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        await DeclareAsync(channel, cancellationToken);

        while (!cancellationToken.IsCancellationRequested)
        {
            var delivery = await channel.BasicGetAsync(plan.Queue, autoAck: false, cancellationToken);
            if (delivery is null)
            {
                await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
                continue;
            }

            await HandleDeliveryAsync(channel, delivery, cancellationToken);
        }
    }

    private async Task DeclareAsync(IChannel channel, CancellationToken cancellationToken)
    {
        await channel.ExchangeDeclareAsync(RabbitEvents.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        var retry = plan.Queue + ".retry";
        var dead = plan.Queue + ".dlq";
        await channel.QueueDeclareAsync(dead, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(
            retry,
            durable: true,
            exclusive: false,
            autoDelete: false,
            new Dictionary<string, object?>
            {
                ["x-dead-letter-exchange"] = string.Empty,
                ["x-dead-letter-routing-key"] = plan.Queue,
            },
            cancellationToken: cancellationToken);
        await channel.QueueDeclareAsync(plan.Queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
        foreach (var key in plan.RoutingKeys)
        {
            await channel.QueueBindAsync(plan.Queue, RabbitEvents.Exchange, key, cancellationToken: cancellationToken);
        }
    }

    private async Task HandleDeliveryAsync(IChannel channel, BasicGetResult delivery, CancellationToken cancellationToken)
    {
        try
        {
            var envelope = EventJson.Read(delivery.Body);
            using var scope = scopes.CreateScope();
            var handler = scope.ServiceProvider.GetRequiredService<THandler>();
            IntegrationAttempt.Set(DeliveryRetry.ReadAttempt(delivery.BasicProperties.Headers));
            try
            {
                await handler.HandleAsync(envelope, cancellationToken);
            }
            finally
            {
                IntegrationAttempt.Set(0);
            }

            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            logger.LogWarning(exception, "Integration message on {Queue} failed.", plan.Queue);
            await MoveFailedAsync(channel, delivery, cancellationToken);
        }
    }

    private async Task MoveFailedAsync(IChannel channel, BasicGetResult delivery, CancellationToken cancellationToken)
    {
        var completed = DeliveryRetry.ReadAttempt(delivery.BasicProperties.Headers) + 1;
        var destination = DeliveryRetry.ShouldDeadLetter(completed) ? plan.Queue + ".dlq" : plan.Queue + ".retry";
        var properties = new BasicProperties
        {
            MessageId = delivery.BasicProperties.MessageId,
            ContentType = "application/json",
            DeliveryMode = DeliveryModes.Persistent,
            Type = delivery.BasicProperties.Type,
            CorrelationId = delivery.BasicProperties.CorrelationId,
            Headers = new Dictionary<string, object?> { ["x-retry-count"] = completed },
            Expiration = DeliveryRetry.ShouldDeadLetter(completed) ? null : ((int)DeliveryRetry.Delay(completed).TotalMilliseconds).ToString(System.Globalization.CultureInfo.InvariantCulture),
        };
        await channel.BasicPublishAsync(string.Empty, destination, mandatory: false, properties, delivery.Body, cancellationToken);
        await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
    }
}
