using System.Text.Json;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Contracts.V1;

namespace Scheduly.ContractTests;

public sealed class EventContractTests
{
    [Fact]
    public void AppointmentBooked_round_trips_and_ignores_unknown_fields()
    {
        var booked = new AppointmentBooked(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
            Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc"),
            Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd"),
            new DateTimeOffset(2026, 6, 15, 7, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 6, 15, 7, 45, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero));
        var payload = EventJson.Serialize(booked);
        var withFutureField = payload.TrimEnd('}') + ",\"futureDiscount\":true}";
        var read = JsonSerializer.Deserialize<AppointmentBooked>(withFutureField, EventJson.Options);
        var bytes = EventJson.EnvelopeBytes(booked.EventId, EventNames.AppointmentBooked, EventVersions.Current, booked.OccurredAt, "corr", payload);
        var envelope = EventJson.Read(bytes);
        var again = EventJson.ReadPayload<AppointmentBooked>(envelope);

        Assert.NotNull(read);
        Assert.Equal(booked, read);
        Assert.Equal(booked, again);
        Assert.Equal("corr", envelope.CorrelationId);
        Assert.Equal(EventVersions.Current, envelope.Version);
    }
}
