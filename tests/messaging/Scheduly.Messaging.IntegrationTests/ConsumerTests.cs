using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scheduly.Availability.Infrastructure.Persistence;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Contracts.V1;
using Testcontainers.PostgreSql;
using Testcontainers.RabbitMq;

namespace Scheduly.Messaging.IntegrationTests;

public sealed class ConsumerTests
{
    [Fact]
    public async Task Poison_message_is_dead_lettered_and_the_next_message_is_handled()
    {
        await using var rabbit = new RabbitMqBuilder("rabbitmq:4-management").Build();
        await rabbit.StartAsync();
        var handler = new CountingHandler();
        var configuration = Config(rabbit.GetConnectionString(), database: null);
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton(handler);
        services.AddIntegrationConsumer<CountingHandler>(configuration, "tests.poison", ["Poison", "Good"]);
        await using var provider = services.BuildServiceProvider();
        foreach (var hosted in provider.GetServices<IHostedService>())
        {
            await hosted.StartAsync(CancellationToken.None);
        }

        await WaitUntilAsync(async () =>
        {
            try
            {
                _ = await RabbitEvents.CountAsync(rabbit.GetConnectionString(), "tests.poison", CancellationToken.None);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        });
        await RabbitEvents.EnsureBoundAsync(rabbit.GetConnectionString(), "tests.poison", ["Poison", "Good"], CancellationToken.None);

        var poison = EventJson.EnvelopeBytes(Guid.NewGuid(), "Poison", 1, DateTimeOffset.UtcNow, "corr", "{}");
        var goodId = Guid.NewGuid();
        var good = EventJson.EnvelopeBytes(goodId, "Good", 1, DateTimeOffset.UtcNow, "corr", "{}");
        await RabbitEvents.PublishAsync(rabbit.GetConnectionString(), "Poison", "corr", Guid.NewGuid(), poison, CancellationToken.None);
        await RabbitEvents.PublishAsync(rabbit.GetConnectionString(), "Good", "corr", goodId, good, CancellationToken.None);

        await WaitUntilAsync(() => Task.FromResult(handler.Good == 1 && DeadLetters(rabbit.GetConnectionString()) == 1));
        Assert.Equal(1, handler.Good);
        Assert.Equal(1u, DeadLetters(rabbit.GetConnectionString()));

        foreach (var hosted in provider.GetServices<IHostedService>())
        {
            await hosted.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Duplicate_delivery_does_not_double_apply_a_block()
    {
        await using var postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await using var rabbit = new RabbitMqBuilder("rabbitmq:4-management").Build();
        await postgres.StartAsync();
        await rabbit.StartAsync();
        var options = new DbContextOptionsBuilder<SchedulyAvailabilityDbContext>().UseNpgsql(postgres.GetConnectionString()).Options;
        await using (var migrate = new SchedulyAvailabilityDbContext(options))
        {
            await migrate.Database.MigrateAsync();
        }

        var configuration = Config(rabbit.GetConnectionString(), postgres.GetConnectionString());
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IConfiguration>(configuration);
        services.AddDbContext<SchedulyAvailabilityDbContext>(builder => builder.UseNpgsql(postgres.GetConnectionString()));
        services.AddIntegrationConsumer<AvailabilityProjection>(configuration, "availability.integration", EventNames.Availability);
        await using var provider = services.BuildServiceProvider();
        foreach (var hosted in provider.GetServices<IHostedService>())
        {
            await hosted.StartAsync(CancellationToken.None);
        }

        await WaitUntilAsync(async () =>
        {
            try
            {
                _ = await RabbitEvents.CountAsync(rabbit.GetConnectionString(), "availability.integration", CancellationToken.None);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        });
        await RabbitEvents.EnsureBoundAsync(
            rabbit.GetConnectionString(),
            "availability.integration",
            EventNames.Availability,
            CancellationToken.None);

        var occurred = new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);
        var booked = new AppointmentBooked(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa01"),
            Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb1"),
            Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc1"),
            Guid.Parse("dddddddd-dddd-dddd-dddd-ddddddddddd1"),
            occurred,
            occurred.AddMinutes(45),
            occurred);
        var body = EventJson.EnvelopeBytes(booked.EventId, EventNames.AppointmentBooked, 1, occurred, "corr", EventJson.Serialize(booked));
        await RabbitEvents.PublishAsync(rabbit.GetConnectionString(), EventNames.AppointmentBooked, "corr", booked.EventId, body, CancellationToken.None);
        await RabbitEvents.PublishAsync(rabbit.GetConnectionString(), EventNames.AppointmentBooked, "corr", booked.EventId, body, CancellationToken.None);

        await WaitUntilAsync(async () => await BlockCountAsync(provider) == 1);
        await Task.Delay(TimeSpan.FromSeconds(1));
        Assert.Equal(1, await BlockCountAsync(provider));

        foreach (var hosted in provider.GetServices<IHostedService>())
        {
            await hosted.StopAsync(CancellationToken.None);
        }
    }

    private static uint DeadLetters(string uri) =>
        RabbitEvents.CountAsync(uri, "tests.poison.dlq", CancellationToken.None).GetAwaiter().GetResult();

    private static async Task<int> BlockCountAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyAvailabilityDbContext>();
        return await db.Blocks.CountAsync();
    }

    private static IConfiguration Config(string rabbit, string? database)
    {
        var values = new Dictionary<string, string?> { ["ConnectionStrings:RabbitMQ"] = rabbit };
        if (database is not null)
        {
            values["ConnectionStrings:Database"] = database;
        }

        return new ConfigurationBuilder().AddInMemoryCollection(values).Build();
    }

    private static async Task WaitUntilAsync(Func<Task<bool>> ready)
    {
        for (var attempt = 0; attempt < 80; attempt++)
        {
            if (await ready())
            {
                return;
            }

            await Task.Delay(TimeSpan.FromMilliseconds(250));
        }

        throw new TimeoutException("Condition was not met.");
    }

    private sealed class CountingHandler : IIntegrationHandler
    {
        public int Good;

        public Task HandleAsync(IntegrationEventEnvelope envelope, CancellationToken cancellationToken)
        {
            if (string.Equals(envelope.Type, "Poison", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("poison");
            }

            Interlocked.Increment(ref Good);
            return Task.CompletedTask;
        }
    }
}
