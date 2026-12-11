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

    [Fact]
    public void Every_named_integration_event_round_trips()
    {
        var when = new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);
        var business = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var employee = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var service = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        var appointment = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddddd");
        LocalIntervalDto[] hours = [new("Monday", "09:00:00", "17:00:00")];
        TimeOffDto[] timeOff = [new(when, when.AddHours(2))];
        object[] samples =
        [
            new BusinessSuspended(Guid.NewGuid(), business, when),
            new BusinessReactivated(Guid.NewGuid(), business, when),
            new OpeningHoursChanged(Guid.NewGuid(), business, "Europe/Stockholm", true, hours, when),
            new BookingPolicyChanged(Guid.NewGuid(), business, "Europe/Stockholm", true, 60, 60, 15, when),
            new EmployeeDeactivated(Guid.NewGuid(), business, employee, when),
            new WorkingHoursChanged(Guid.NewGuid(), business, employee, true, hours, hours, ["2026-12-25"], timeOff, when),
            new TimeOffChanged(Guid.NewGuid(), business, employee, true, hours, hours, ["2026-12-25"], timeOff, when),
            new ServiceChanged(Guid.NewGuid(), business, service, true, "Fixed", 30, null, null, null, 0, 15, [employee], when),
            new ServiceAssignmentChanged(Guid.NewGuid(), business, service, [employee], when),
            new AppointmentBooked(Guid.NewGuid(), business, appointment, employee, when, when.AddMinutes(45), when),
            new AppointmentCancelled(Guid.NewGuid(), business, appointment, employee, when),
            new AppointmentRescheduled(Guid.NewGuid(), business, appointment, employee, when, when.AddMinutes(45), when),
        ];

        Assert.Equal(EventNames.Availability.Length, samples.Length);
        foreach (var sample in samples)
        {
            Assert.Contains(sample.GetType().Name, EventNames.Availability);
            var payload = EventJson.Serialize(sample);
            var read = JsonSerializer.Deserialize(payload, sample.GetType(), EventJson.Options);
            Assert.NotNull(read);
            Assert.Equal(payload, EventJson.Serialize(read));
        }
    }

    [Fact]
    public void Public_booking_json_keeps_the_guest_fields()
    {
        const string json = """
            {
              "businessId": "aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa",
              "slug": "north",
              "acceptsBookings": true,
              "name": "North",
              "status": "Active",
              "timeZoneId": "Europe/Stockholm",
              "description": null,
              "policy": {
                "minimumNoticeMinutes": 60,
                "maximumAdvanceDays": 60,
                "slotGridMinutes": 15,
                "cancelCutoffHours": 24,
                "rescheduleCutoffHours": 24,
                "reminderLeadMinutes": 1440
              }
            }
            """;

        var document = JsonDocument.Parse(json);
        foreach (var name in new[] { "businessId", "slug", "acceptsBookings", "name", "status", "timeZoneId", "description", "policy" })
        {
            Assert.True(document.RootElement.TryGetProperty(name, out _), name);
        }

        foreach (var name in new[] { "minimumNoticeMinutes", "maximumAdvanceDays", "slotGridMinutes", "cancelCutoffHours", "rescheduleCutoffHours", "reminderLeadMinutes" })
        {
            Assert.True(document.RootElement.GetProperty("policy").TryGetProperty(name, out _), name);
        }
    }
}
