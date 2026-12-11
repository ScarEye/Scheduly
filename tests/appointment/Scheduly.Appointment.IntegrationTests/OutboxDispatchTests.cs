using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scheduly.Appointment.Infrastructure.Persistence;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Contracts.V1;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace Scheduly.Appointment.IntegrationTests;

public sealed class OutboxDispatchTests : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private RabbitMqContainer? _rabbit;
    private AppointmentApiFactory? _factory;
    private string _rabbitUri = string.Empty;

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
        _rabbit = new RabbitMqBuilder("rabbitmq:4-management").Build();
        await _postgres.StartAsync();
        _factory = new AppointmentApiFactory(_postgres.GetConnectionString());
    }

    public async Task DisposeAsync()
    {
        if (_factory is not null)
        {
            await _factory.DisposeAsync();
        }

        if (_rabbit is not null)
        {
            await _rabbit.DisposeAsync();
        }

        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }

    [Fact]
    public async Task Broker_stopped_keeps_the_booking_and_publishes_when_it_returns()
    {
        using var client = _factory!.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(
            "Bearer",
            TestJwt.User(_factory.World.OwnerId, _factory.World.BusinessId, "BusinessOwner"));
        var start = new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.FromHours(2));
        var payload = JsonSerializer.Serialize(new Dictionary<string, object?>
        {
            ["serviceId"] = _factory.World.ServiceId,
            ["employeeId"] = _factory.World.EmployeeId,
            ["start"] = start,
            ["customerName"] = "Ada",
            ["customerEmail"] = "ada@example.com",
        });
        using var request = new HttpRequestMessage(HttpMethod.Post, "/api/appointments");
        request.Headers.TryAddWithoutValidation("Idempotency-Key", "broker-down");
        request.Content = new StringContent(payload, Encoding.UTF8, "application/json");
        var created = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Created, created.StatusCode);
        Assert.Equal(1, await CountAsync(published: false));

        await _rabbit!.StartAsync();
        _rabbitUri = _rabbit.GetConnectionString();
        await RabbitEvents.EnsureBoundAsync(_rabbitUri, "appointment.observed", [EventNames.AppointmentBooked], CancellationToken.None);
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Database"] = _postgres!.GetConnectionString(),
            ["ConnectionStrings:RabbitMQ"] = _rabbitUri,
        }).Build();
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddOutboxDispatcher(configuration);
        await using var provider = services.BuildServiceProvider();
        foreach (var hosted in provider.GetServices<IHostedService>())
        {
            await hosted.StartAsync(CancellationToken.None);
        }

        var published = false;
        var queued = 0u;
        for (var attempt = 0; attempt < 40 && !published; attempt++)
        {
            await Task.Delay(TimeSpan.FromMilliseconds(250));
            published = await CountAsync(published: true) == 1;
            if (published)
            {
                queued = await RabbitEvents.CountAsync(_rabbitUri, "appointment.observed", CancellationToken.None);
            }
        }

        foreach (var hosted in provider.GetServices<IHostedService>())
        {
            await hosted.StopAsync(CancellationToken.None);
        }

        Assert.True(published);
        Assert.Equal(1u, queued);
    }

    private async Task<int> CountAsync(bool published)
    {
        using var scope = _factory!.Services.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyAppointmentDbContext>();
        var rows = db.Set<OutboxMessage>().AsQueryable();
        rows = published ? rows.Where(row => row.PublishedAt != null) : rows.Where(row => row.PublishedAt == null);
        return await rows.CountAsync();
    }
}
