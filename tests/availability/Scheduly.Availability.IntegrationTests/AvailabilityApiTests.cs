using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Scheduly.Availability.Application;

namespace Scheduly.Availability.IntegrationTests;

public sealed class AvailabilityApiTests(AvailabilityApiFactory factory) : IClassFixture<AvailabilityApiFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private static readonly Guid BusinessId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
    private static readonly Guid ServiceId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");

    [Fact]
    public async Task Dashboard_ReturnsWarsawSlotsFromStubbedServices()
    {
        factory.World.BusinessFails = false;
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.User(Guid.NewGuid(), BusinessId));

        var response = await client.GetAsync($"/api/availability?serviceId={ServiceId}&date=2026-06-15");
        var body = await response.Content.ReadFromJsonAsync<AvailabilityView>(Json);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.NotNull(body);
        Assert.Equal("Europe/Warsaw", body.TimeZoneId);
        Assert.Equal(30, body.DurationMinutes);
        Assert.Equal(new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.FromHours(2)), body.Slots[0].Start);
        Assert.Equal("09:00", body.Slots[0].LocalStart);
        Assert.Contains(body.Slots, slot => slot.LocalStart == "16:30");
        Assert.DoesNotContain(body.Slots, slot => slot.LocalStart == "16:45");
    }

    [Fact]
    public async Task DependencyFailure_Is503RatherThanAnEmptyDay()
    {
        factory.World.BusinessFails = true;
        try
        {
            using var client = factory.CreateClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.User(Guid.NewGuid(), BusinessId));
            var response = await client.GetAsync($"/api/availability?serviceId={ServiceId}&date=2026-06-15");
            var problem = await response.Content.ReadFromJsonAsync<JsonElement>(Json);

            Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
            Assert.Equal(503, problem.GetProperty("status").GetInt32());
            Assert.Equal("dependency", problem.GetProperty("title").GetString());
            Assert.False(problem.TryGetProperty("slots", out _));
        }
        finally
        {
            factory.World.BusinessFails = false;
        }
    }

    [Fact]
    public async Task InternalRoute_AcceptsInternalJwt()
    {
        factory.World.BusinessFails = false;
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.Internal("availability.slots.read"));

        var response = await client.GetAsync($"/internal/businesses/{BusinessId}/availability?serviceId={ServiceId}&date=2026-06-15");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
    }

    [Fact]
    public async Task InternalRoute_RejectsUserJwt()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.User(Guid.NewGuid(), BusinessId));

        var response = await client.GetAsync($"/internal/businesses/{BusinessId}/availability?serviceId={ServiceId}&date=2026-06-15");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }

    [Fact]
    public async Task Other_business_queries_its_own_id()
    {
        factory.World.BusinessFails = false;
        var other = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff");
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.User(Guid.NewGuid(), other));

        var response = await client.GetAsync($"/api/availability?serviceId={ServiceId}&date=2026-06-15");

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Contains(other.ToString(), factory.World.LastBookingContextPath, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(BusinessId.ToString(), factory.World.LastBookingContextPath, StringComparison.OrdinalIgnoreCase);
    }
}

public sealed class StubWorld
{
    public bool BusinessFails { get; set; }

    public string? LastBookingContextPath { get; set; }

    public Guid EmployeeId { get; } = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");
}

public sealed class AvailabilityApiFactory : WebApplicationFactory<Program>
{
    public StubWorld World { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(WebHostDefaults.EnvironmentKey, "Testing");
        builder.UseSetting("ConnectionStrings:Database", "Host=localhost;Port=1;Database=scheduly_availability;Username=scheduly;Password=scheduly_dev_password");
        builder.UseSetting("Jwt:Issuer", "scheduly-identity");
        builder.UseSetting("Jwt:Audience", "scheduly-api");
        builder.UseSetting("Jwt:InternalAudience", "scheduly-internal");
        builder.UseSetting("Jwt:SigningKey", TestJwt.SigningKey);
        builder.UseSetting("Identity:BaseUrl", "http://identity.test");
        builder.UseSetting("Identity:ClientId", "availability");
        builder.UseSetting("Identity:ClientSecret", "local-only-availability-secret");
        builder.UseSetting("Business:BaseUrl", "http://business.test");
        builder.UseSetting("Employee:BaseUrl", "http://employee.test");
        builder.UseSetting("Catalog:BaseUrl", "http://catalog.test");
        builder.UseSetting("Appointment:BaseUrl", "http://appointment.test");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<TimeProvider>();
            services.AddSingleton<TimeProvider>(new FixedTimeProvider(new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero)));
            services.AddSingleton(World);
            services.ConfigureAll<HttpClientFactoryOptions>(options =>
            {
                options.HttpMessageHandlerBuilderActions.Add(handlerBuilder =>
                {
                    handlerBuilder.PrimaryHandler = new StubHandler(handlerBuilder.Services.GetRequiredService<StubWorld>());
                });
            });
        });
    }
}

public sealed class FixedTimeProvider(DateTimeOffset utcNow) : TimeProvider
{
    public override DateTimeOffset GetUtcNow() => utcNow;
}
