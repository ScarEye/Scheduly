using System.Net;
using System.Text;
using System.Text.Json;

namespace Scheduly.Availability.IntegrationTests;

public sealed class StubHandler(StubWorld world) : HttpMessageHandler
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var path = request.RequestUri?.AbsolutePath ?? string.Empty;
        if (path.Contains("/internal/tokens", StringComparison.Ordinal))
        {
            return Task.FromResult(JsonBody(new { accessToken = "stub-token", expiresIn = 300 }));
        }

        if (path.Contains("/booking-context", StringComparison.Ordinal))
        {
            world.LastBookingContextPath = path;
            if (world.BusinessFails)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
            }

            return Task.FromResult(JsonBody(new
            {
                businessId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                timeZoneId = "Europe/Warsaw",
                status = "Active",
                acceptsBookings = true,
                policy = new { minimumNoticeMinutes = 60, maximumAdvanceDays = 60, slotGridMinutes = 15, cancelCutoffHours = 24, rescheduleCutoffHours = 24 },
                hours = new[] { new { day = "Monday", open = "09:00:00", close = "17:00:00" } },
            }));
        }

        if (path.Contains("/services/", StringComparison.Ordinal))
        {
            return Task.FromResult(JsonBody(new
            {
                id = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb"),
                active = true,
                durationMode = "Fixed",
                durationMinutes = 30,
                minMinutes = (int?)null,
                maxMinutes = (int?)null,
                stepMinutes = (int?)null,
                bufferBeforeMinutes = 0,
                bufferAfterMinutes = 0,
                employeeIds = new[] { world.EmployeeId },
            }));
        }

        if (path.Contains("/calendar", StringComparison.Ordinal))
        {
            return Task.FromResult(JsonBody(new
            {
                employeeId = world.EmployeeId,
                businessId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
                active = true,
                weeklyHours = new[] { new { day = "Monday", startsAt = "09:00:00", endsAt = "17:00:00" } },
                breaks = Array.Empty<object>(),
                holidays = Array.Empty<object>(),
                timeOff = Array.Empty<object>(),
            }));
        }

        if (path.Contains("/blocked-ranges", StringComparison.Ordinal))
        {
            return Task.FromResult(JsonBody(Array.Empty<object>()));
        }

        return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
    }

    private static HttpResponseMessage JsonBody(object body)
    {
        var json = JsonSerializer.Serialize(body, Json);
        return new HttpResponseMessage(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json"),
        };
    }
}
