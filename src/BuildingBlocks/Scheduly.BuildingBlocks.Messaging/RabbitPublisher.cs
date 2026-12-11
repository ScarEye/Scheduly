using RabbitMQ.Client;

namespace Scheduly.BuildingBlocks.Messaging;

public sealed class RabbitPublisher(string uri) : IAsyncDisposable
{
    private readonly SemaphoreSlim _gate = new(1, 1);
    private IConnection? _connection;
    private IChannel? _channel;

    public async Task PublishAsync(
        string routingKey,
        string? correlationId,
        Guid eventId,
        ReadOnlyMemory<byte> body,
        CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            var channel = await OpenAsync(cancellationToken);
            try
            {
                var properties = new BasicProperties
                {
                    MessageId = eventId.ToString("D"),
                    ContentType = "application/json",
                    DeliveryMode = DeliveryModes.Persistent,
                    Type = routingKey,
                    CorrelationId = string.IsNullOrWhiteSpace(correlationId) ? null : correlationId,
                };
                await channel.BasicPublishAsync(RabbitEvents.Exchange, routingKey, mandatory: true, properties, body, cancellationToken);
            }
            catch
            {
                await CloseAsync();
                throw;
            }
        }
        finally
        {
            _gate.Release();
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _gate.WaitAsync();
        try
        {
            await CloseAsync();
        }
        finally
        {
            _gate.Release();
            _gate.Dispose();
        }
    }

    private async Task<IChannel> OpenAsync(CancellationToken cancellationToken)
    {
        if (_channel is { IsOpen: true })
        {
            return _channel;
        }

        await CloseAsync();
        var factory = new ConnectionFactory { Uri = new Uri(uri) };
        _connection = await factory.CreateConnectionAsync(cancellationToken);
        _channel = await _connection.CreateChannelAsync(
            new CreateChannelOptions(publisherConfirmationsEnabled: true, publisherConfirmationTrackingEnabled: true),
            cancellationToken);
        await _channel.ExchangeDeclareAsync(RabbitEvents.Exchange, ExchangeType.Topic, durable: true, autoDelete: false, cancellationToken: cancellationToken);
        foreach (var (queue, keys) in IntegrationQueues.Subscriptions)
        {
            await _channel.QueueDeclareAsync(queue, durable: true, exclusive: false, autoDelete: false, cancellationToken: cancellationToken);
            foreach (var key in keys)
            {
                await _channel.QueueBindAsync(queue, RabbitEvents.Exchange, key, cancellationToken: cancellationToken);
            }
        }

        return _channel;
    }

    private async Task CloseAsync()
    {
        if (_channel is not null)
        {
            await _channel.DisposeAsync();
            _channel = null;
        }

        if (_connection is not null)
        {
            await _connection.DisposeAsync();
            _connection = null;
        }
    }
}
