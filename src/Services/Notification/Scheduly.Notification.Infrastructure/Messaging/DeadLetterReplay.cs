using Microsoft.Extensions.Configuration;
using RabbitMQ.Client;
using Scheduly.BuildingBlocks.Messaging;

namespace Scheduly.Notification.Infrastructure.Messaging;

public static class NotificationQueues
{
    public const string Appointments = IntegrationQueues.Notifications;
}

public sealed class DeadLetterReplay(IConfiguration configuration)
{
    public async Task<int> ExecuteAsync(CancellationToken cancellationToken)
    {
        var rabbit = configuration.GetConnectionString("RabbitMQ");
        if (string.IsNullOrWhiteSpace(rabbit))
        {
            return 0;
        }

        var factory = new ConnectionFactory { Uri = new Uri(rabbit) };
        await using var connection = await factory.CreateConnectionAsync(cancellationToken);
        await using var channel = await connection.CreateChannelAsync(cancellationToken: cancellationToken);
        var moved = 0;
        while (moved < 20)
        {
            var delivery = await channel.BasicGetAsync(NotificationQueues.Appointments + ".dlq", autoAck: false, cancellationToken);
            if (delivery is null)
            {
                break;
            }

            var properties = new BasicProperties
            {
                MessageId = delivery.BasicProperties.MessageId,
                ContentType = "application/json",
                DeliveryMode = DeliveryModes.Persistent,
                Type = delivery.BasicProperties.Type,
                CorrelationId = delivery.BasicProperties.CorrelationId,
                Headers = new Dictionary<string, object?> { ["x-retry-count"] = 0 },
            };
            await channel.BasicPublishAsync(string.Empty, NotificationQueues.Appointments, mandatory: false, properties, delivery.Body, cancellationToken);
            await channel.BasicAckAsync(delivery.DeliveryTag, multiple: false, cancellationToken);
            moved++;
        }

        return moved;
    }
}
