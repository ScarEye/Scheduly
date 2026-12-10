using System.Net;
using System.Text;
using Scheduly.Availability.Infrastructure;

namespace Scheduly.Availability.IntegrationTests;

public sealed class ScheduleContractTests
{
    [Fact]
    public async Task BusinessEmployeeCatalogAndBlocks_MatchTheInternalJsonShapes()
    {
        var businessId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var serviceId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var employeeId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
        using var business = Client(new Dictionary<string, string>
        {
            ["internal/businesses/" + businessId + "/booking-context"] = """
                {"timeZoneId":"Europe/Warsaw","acceptsBookings":true,"policy":{"minimumNoticeMinutes":60,"maximumAdvanceDays":60,"slotGridMinutes":15},"hours":[{"day":"Monday","open":"09:00:00","close":"17:00:00"}]}
                """,
        });
        using var catalog = Client(new Dictionary<string, string>
        {
            [$"internal/businesses/{businessId}/services/{serviceId}"] = """
                {"active":true,"durationMode":"Fixed","durationMinutes":30,"bufferBeforeMinutes":10,"bufferAfterMinutes":5,"employeeIds":["cccccccc-cccc-cccc-cccc-cccccccccccc"]}
                """,
        });
        using var employee = Client(new Dictionary<string, string>
        {
            [$"internal/businesses/{businessId}/employees/{employeeId}/calendar"] = """
                {"employeeId":"cccccccc-cccc-cccc-cccc-cccccccccccc","active":true,"weeklyHours":[{"day":"Monday","startsAt":"09:00:00","endsAt":"17:00:00"}],"breaks":[{"day":"Monday","startsAt":"12:00:00","endsAt":"12:30:00"}],"holidays":[{"date":"2026-12-25","name":"Christmas"}],"timeOff":[{"id":"dddddddd-dddd-dddd-dddd-dddddddddddd","startsAt":"2026-06-15T10:00:00+02:00","endsAt":"2026-06-15T12:00:00+02:00","note":null}]}
                """,
        });
        using var appointment = Client(new Dictionary<string, string>
        {
            [$"internal/businesses/{businessId}/employees/{employeeId}/blocked-ranges"] = """
                [{"start":"2026-06-15T09:00:00+02:00","end":"2026-06-15T09:30:00+02:00"}]
                """,
        });

        var schedule = await new BusinessScheduleClient(business, new FakeTokens()).GetAsync(businessId, CancellationToken.None);
        var service = await new ServiceCatalogClient(catalog, new FakeTokens()).GetAsync(businessId, serviceId, CancellationToken.None);
        var calendar = await new EmployeeCalendarClient(employee, new FakeTokens()).GetAsync(
            businessId,
            employeeId,
            DateTimeOffset.Parse("2026-06-14T22:00:00Z"),
            DateTimeOffset.Parse("2026-06-15T22:00:00Z"),
            CancellationToken.None);
        var blocks = await new BlockedRangeClient(appointment, new FakeTokens()).GetAsync(
            businessId,
            employeeId,
            DateTimeOffset.Parse("2026-06-14T22:00:00Z"),
            DateTimeOffset.Parse("2026-06-15T22:00:00Z"),
            CancellationToken.None);

        Assert.True(schedule.IsSuccess);
        Assert.Equal("Europe/Warsaw", schedule.Value!.TimeZoneId);
        Assert.Equal(new TimeOnly(9, 0), schedule.Value.OpeningHours[0].StartsAt);
        Assert.True(service.IsSuccess);
        Assert.Equal(30, service.Value!.FixedMinutes);
        Assert.Equal(10, service.Value.BufferBeforeMinutes);
        Assert.Equal(employeeId, Assert.Single(service.Value.EmployeeIds));
        Assert.True(calendar.IsSuccess);
        Assert.Equal(new TimeOnly(12, 0), calendar.Value!.Breaks[0].StartsAt);
        Assert.Equal(new DateOnly(2026, 12, 25), calendar.Value.Holidays[0]);
        Assert.Single(calendar.Value.TimeOff);
        Assert.True(blocks.IsSuccess);
        Assert.Equal(new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.FromHours(2)), blocks.Value![0].Start);
    }

    [Fact]
    public async Task UnreadableSchedule_IsADependencyFailure()
    {
        using var http = new HttpClient(new StatusHandler(HttpStatusCode.InternalServerError))
        {
            BaseAddress = new Uri("http://business.test/"),
        };

        var result = await new BusinessScheduleClient(http, new FakeTokens()).GetAsync(Guid.NewGuid(), CancellationToken.None);

        Assert.False(result.IsSuccess);
        Assert.Equal("dependency", result.Failure!.Code);
    }

    private static HttpClient Client(IReadOnlyDictionary<string, string> payloads) =>
        new(new MapHandler(payloads)) { BaseAddress = new Uri("http://upstream.test/") };

    private sealed class FakeTokens : IInternalTokens
    {
        public Task<string> GetAsync(string scope, CancellationToken cancellationToken) => Task.FromResult("token");
    }

    private sealed class MapHandler(IReadOnlyDictionary<string, string> payloads) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            var match = payloads.FirstOrDefault(item => path.Contains(item.Key, StringComparison.Ordinal));
            if (match.Value is null)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent(match.Value, Encoding.UTF8, "application/json"),
            });
        }
    }

    private sealed class StatusHandler(HttpStatusCode status) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(status));
    }
}
