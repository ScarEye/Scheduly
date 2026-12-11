using System.Text.Json;
using Scheduly.Contracts.V1;

namespace Scheduly.BuildingBlocks.Messaging;

public static class EventJson
{
    public static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
    };

    public static string Serialize<T>(T value) => JsonSerializer.Serialize(value, value?.GetType() ?? typeof(T), Options);

    public static IntegrationEventEnvelope Read(ReadOnlyMemory<byte> body)
    {
        var envelope = JsonSerializer.Deserialize<IntegrationEventEnvelope>(body.Span, Options);
        if (envelope is null || envelope.EventId == Guid.Empty || string.IsNullOrWhiteSpace(envelope.Type))
        {
            throw new JsonException("Integration event envelope is incomplete.");
        }

        return envelope;
    }

    public static T ReadPayload<T>(IntegrationEventEnvelope envelope)
    {
        var payload = envelope.Payload.Deserialize<T>(Options);
        if (payload is null)
        {
            throw new JsonException($"Payload for {envelope.Type} could not be read.");
        }

        return payload;
    }

    public static ReadOnlyMemory<byte> EnvelopeBytes(
        Guid eventId,
        string type,
        int version,
        DateTimeOffset occurredAt,
        string? correlationId,
        string payloadJson)
    {
        using var payload = JsonDocument.Parse(payloadJson);
        var envelope = new IntegrationEventEnvelope(eventId, type, version, occurredAt, correlationId, payload.RootElement);
        return JsonSerializer.SerializeToUtf8Bytes(envelope, Options);
    }
}
