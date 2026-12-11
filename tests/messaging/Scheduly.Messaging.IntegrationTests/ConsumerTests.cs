using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scheduly.Availability.Infrastructure;
using Scheduly.Availability.Infrastructure.Persistence;
using Scheduly.BuildingBlocks.Application;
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
        Assert.Equal("corr", handler.CorrelationId);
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
        Assert.Equal(0, await CopiedStreamsAsync(provider));

        foreach (var hosted in provider.GetServices<IHostedService>())
        {
            await hosted.StopAsync(CancellationToken.None);
        }
    }

    [Fact]
    public async Task Publish_without_a_binding_is_rejected()
    {
        await using var rabbit = new RabbitMqBuilder("rabbitmq:4-management").Build();
        await rabbit.StartAsync();
        var body = EventJson.EnvelopeBytes(Guid.NewGuid(), "UnboundEvent", 1, DateTimeOffset.UtcNow, "corr", "{}");

        await Assert.ThrowsAnyAsync<Exception>(() => RabbitEvents.PublishAsync(
            rabbit.GetConnectionString(),
            "UnboundEvent",
            "corr",
            Guid.NewGuid(),
            body,
            CancellationToken.None));
    }

    [Fact]
    public async Task Publisher_keeps_the_message_until_the_consumer_starts()
    {
        await using var rabbit = new RabbitMqBuilder("rabbitmq:4-management").Build();
        await rabbit.StartAsync();
        var occurred = new DateTimeOffset(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);
        var booked = new AppointmentBooked(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa02"),
            Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb2"),
            Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc2"),
            Guid.Parse("dddddddd-dddd-dddd-dddd-ddddddddddd2"),
            occurred,
            occurred.AddMinutes(30),
            occurred);
        var body = EventJson.EnvelopeBytes(booked.EventId, EventNames.AppointmentBooked, 1, occurred, "corr", EventJson.Serialize(booked));

        await RabbitEvents.PublishAsync(rabbit.GetConnectionString(), EventNames.AppointmentBooked, "corr", booked.EventId, body, CancellationToken.None);

        Assert.Equal(1u, await RabbitEvents.CountAsync(rabbit.GetConnectionString(), IntegrationQueues.Availability, CancellationToken.None));
        Assert.Equal(1u, await RabbitEvents.CountAsync(rabbit.GetConnectionString(), IntegrationQueues.Notifications, CancellationToken.None));
    }

    [Fact]
    public async Task First_appointment_event_copies_blocks_that_already_exist()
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

        var businessId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbb3");
        var employeeId = Guid.Parse("dddddddd-dddd-dddd-dddd-ddddddddddd3");
        var keptId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc3");
        var cancelledId = Guid.Parse("cccccccc-cccc-cccc-cccc-ccccccccccc4");
        var occurred = new DateTimeOffset(2026, 6, 2, 9, 0, 0, TimeSpan.Zero);
        var configuration = Config(rabbit.GetConnectionString(), postgres.GetConnectionString());
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IConfiguration>(configuration);
        services.AddSingleton<IBlockHistory>(new ScriptedHistory(
        [
            new BlockSeed(keptId, occurred, occurred.AddMinutes(30)),
        ]));
        services.AddDbContext<SchedulyAvailabilityDbContext>(builder => builder.UseNpgsql(postgres.GetConnectionString()));
        services.AddIntegrationConsumer<AvailabilityProjection>(configuration, IntegrationQueues.Availability, EventNames.Availability);
        await using var provider = services.BuildServiceProvider();
        foreach (var hosted in provider.GetServices<IHostedService>())
        {
            await hosted.StartAsync(CancellationToken.None);
        }

        await WaitUntilAsync(async () =>
        {
            try
            {
                _ = await RabbitEvents.CountAsync(rabbit.GetConnectionString(), IntegrationQueues.Availability, CancellationToken.None);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        });

        var cancelled = new AppointmentCancelled(
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa03"),
            businessId,
            cancelledId,
            employeeId,
            occurred.AddMinutes(5));
        var body = EventJson.EnvelopeBytes(cancelled.EventId, EventNames.AppointmentCancelled, 1, cancelled.OccurredAt, "corr-cancel", EventJson.Serialize(cancelled));
        await RabbitEvents.PublishAsync(rabbit.GetConnectionString(), EventNames.AppointmentCancelled, "corr-cancel", cancelled.EventId, body, CancellationToken.None);

        await WaitUntilAsync(async () => await BlockCountAsync(provider) == 1 && await CopiedStreamsAsync(provider) == 1);
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyAvailabilityDbContext>();
        Assert.Equal(keptId, await db.Blocks.Select(row => row.AppointmentId).SingleAsync());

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

    private static async Task<int> CopiedStreamsAsync(ServiceProvider provider)
    {
        using var scope = provider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyAvailabilityDbContext>();
        return await db.BlockStreams.CountAsync(row => row.Copied);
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

        public string? CorrelationId;

        public Task HandleAsync(IntegrationEventEnvelope envelope, CancellationToken cancellationToken)
        {
            CorrelationId = Correlation.Current;
            if (string.Equals(envelope.Type, "Poison", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("poison");
            }

            Interlocked.Increment(ref Good);
            return Task.CompletedTask;
        }
    }

    private sealed class ScriptedHistory(IReadOnlyList<BlockSeed> seeds) : IBlockHistory
    {
        public Task<Result<IReadOnlyList<BlockSeed>>> ListAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken) =>
            Task.FromResult(Result<IReadOnlyList<BlockSeed>>.Success(seeds));
    }
}
