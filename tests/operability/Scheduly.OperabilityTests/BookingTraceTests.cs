extern alias bff;

using System.Diagnostics;
using Xunit;
using System.Net;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Http;
using Testcontainers.Redis;

namespace Scheduly.OperabilityTests;

public sealed class BookingTraceTests(BookingTraceTests.BookingInfra infra) : IClassFixture<BookingTraceTests.BookingInfra>
{
    [Fact]
    public async Task Public_create_propagates_one_booking_trace_to_appointment()
    {
        var names = new List<string>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = static source => source.Name is "Scheduly" or "System.Net.Http" || source.Name.Contains("AspNetCore", StringComparison.Ordinal),
            Sample = static (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            SampleUsingParentId = static (ref ActivityCreationOptions<string> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = activity => names.Add(activity.DisplayName),
        };
        ActivitySource.AddActivityListener(listener);

        using var client = infra.Factory.CreateClient();
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/public/businesses/traced/appointments");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", "trace-1");
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", "203.0.113.40");
        request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, response.StatusCode);
        Assert.Contains(names, name => name.Contains("booking.create", StringComparison.Ordinal));
        Assert.Matches("^00-[0-9a-f]{32}-[0-9a-f]{16}-[0-9a-f]{2}$", infra.Factory.Calls.TraceParent);
        Assert.DoesNotContain("ada.guest@example.com", infra.Factory.Calls.TraceParent ?? string.Empty, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Public_create_is_rate_limited()
    {
        using var factory = infra.Factory.WithWebHostBuilder(builder => builder.UseSetting("RateLimiting:PublicBookingPermitLimit", "1"));
        using var client = factory.CreateClient();

        var first = await PostAsync(client, "limited", "203.0.113.41", "limited-1");
        var second = await PostAsync(client, "limited", "203.0.113.41", "limited-2");

        Assert.Equal(HttpStatusCode.Created, first.StatusCode);
        Assert.Equal(HttpStatusCode.TooManyRequests, second.StatusCode);
    }

    [Fact]
    public async Task Public_employee_json_is_id_and_name_only()
    {
        using var client = infra.Factory.CreateClient();
        var response = await client.GetAsync("/api/public/businesses/north/employees");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains("\"id\"", body, StringComparison.Ordinal);
        Assert.Contains("\"name\"", body, StringComparison.Ordinal);
        Assert.Contains("Ada", body, StringComparison.Ordinal);
        Assert.DoesNotContain("ada.guest@example.com", body, StringComparison.Ordinal);
        Assert.DoesNotContain("phone", body, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Public_business_json_keeps_the_guest_fields()
    {
        using var client = infra.Factory.CreateClient();
        var response = await client.GetAsync("/api/public/businesses/north");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        foreach (var name in new[] { "businessId", "slug", "acceptsBookings", "name", "status", "timeZoneId", "policy" })
        {
            Assert.Contains(name, body, StringComparison.Ordinal);
        }
    }

    private static async Task<HttpResponseMessage> PostAsync(HttpClient client, string slug, string ip, string key)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, $"/api/public/businesses/{slug}/appointments");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", key);
        request.Headers.TryAddWithoutValidation("X-Forwarded-For", ip);
        request.Content = new StringContent("{}", Encoding.UTF8, "application/json");
        return await client.SendAsync(request);
    }

    public sealed class BookingInfra : IAsyncLifetime
    {
        private RedisContainer? _redis;

        public BookingBffFactory Factory { get; private set; } = null!;

        public async Task InitializeAsync()
        {
            _redis = new RedisBuilder("redis:7-alpine").Build();
            await _redis.StartAsync();
            Factory = new BookingBffFactory(_redis.GetConnectionString());
        }

        public async Task DisposeAsync()
        {
            if (Factory is not null)
            {
                await Factory.DisposeAsync();
            }

            if (_redis is not null)
            {
                await _redis.DisposeAsync();
            }
        }
    }

    public sealed class BookingBffFactory : WebApplicationFactory<bff::Program>
    {
        private readonly string _redis;

        public BookingBffFactory(string redis) => _redis = redis;

        public Downstream Calls { get; } = new();

        protected override void ConfigureWebHost(IWebHostBuilder builder)
        {
            builder.UseSetting(WebHostDefaults.EnvironmentKey, "Testing");
            builder.UseSetting("ConnectionStrings:Redis", _redis);
            builder.UseSetting("Identity:BaseUrl", "http://identity.test/");
            builder.UseSetting("Identity:ClientId", "booking-bff");
            builder.UseSetting("Identity:ClientSecret", "local-only-bff-secret");
            builder.UseSetting("Business:BaseUrl", "http://business.test/");
            builder.UseSetting("Catalog:BaseUrl", "http://catalog.test/");
            builder.UseSetting("Employee:BaseUrl", "http://employee.test/");
            builder.UseSetting("Availability:BaseUrl", "http://availability.test/");
            builder.UseSetting("Appointment:BaseUrl", "http://appointment.test/");
            builder.UseSetting("RateLimiting:PublicBookingPermitLimit", "20");
            builder.UseSetting("RateLimiting:WindowSeconds", "60");
            builder.ConfigureServices(services =>
            {
                services.AddSingleton(Calls);
                services.ConfigureAll<HttpClientFactoryOptions>(options =>
                {
                    options.HttpMessageHandlerBuilderActions.Add(handlerBuilder =>
                    {
                        handlerBuilder.PrimaryHandler = new DownstreamHandler(handlerBuilder.Services.GetRequiredService<Downstream>());
                    });
                });
            });
        }
    }

    public sealed class Downstream
    {
        public string? TraceParent { get; set; }
    }

    private sealed class DownstreamHandler(Downstream calls) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var path = request.RequestUri?.AbsolutePath ?? string.Empty;
            if (path.Contains("/internal/tokens", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """{"accessToken":"stub-token","expiresIn":300}"""));
            }

            if (path.Contains("/by-slug/", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """
                    {"businessId":"aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa","slug":"north","acceptsBookings":true,"name":"North","status":"Active","timeZoneId":"Europe/Stockholm","description":null,"policy":{"minimumNoticeMinutes":60,"maximumAdvanceDays":60,"slotGridMinutes":15,"cancelCutoffHours":24,"rescheduleCutoffHours":24,"reminderLeadMinutes":1440}}
                    """));
            }

            if (path.EndsWith("/employees", StringComparison.Ordinal))
            {
                return Task.FromResult(Json(HttpStatusCode.OK, """
                    [{"id":"bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb","name":"Ada","active":true,"email":"ada.guest@example.com","phone":"+15550001111"}]
                    """));
            }

            if (path.Contains("/appointments", StringComparison.Ordinal))
            {
                if (request.Headers.TryGetValues("traceparent", out var values))
                {
                    calls.TraceParent = values.FirstOrDefault();
                }
                return Task.FromResult(Json(HttpStatusCode.Created, """{"id":"cccccccc-cccc-cccc-cccc-cccccccccccc","status":"confirmed"}"""));
            }

            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }

        private static HttpResponseMessage Json(HttpStatusCode status, string body) =>
            new(status)
            {
                Content = new StringContent(body, Encoding.UTF8, "application/json"),
            };
    }
}
