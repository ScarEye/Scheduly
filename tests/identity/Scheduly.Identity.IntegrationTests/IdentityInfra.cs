using DotNet.Testcontainers.Builders;
using DotNet.Testcontainers.Containers;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace Scheduly.Identity.IntegrationTests;

public sealed class IdentityInfra : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private RedisContainer? _redis;
    private IContainer? _mailpit;

    public IdentityApiFactory Factory { get; private set; } = null!;

    public int MailpitHttpPort { get; private set; }

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
        _redis = new RedisBuilder("redis:7-alpine").Build();
        _mailpit = new ContainerBuilder("axllent/mailpit:v1.27")
            .WithPortBinding(8025, true)
            .WithPortBinding(1025, true)
            .WithWaitStrategy(Wait.ForUnixContainer().UntilHttpRequestIsSucceeded(request => request.ForPort(8025).ForPath("/livez")))
            .Build();

        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync(), _mailpit.StartAsync());
        MailpitHttpPort = _mailpit.GetMappedPublicPort(8025);
        Factory = new IdentityApiFactory(_postgres.GetConnectionString(), _redis.GetConnectionString(), "localhost", _mailpit.GetMappedPublicPort(1025));
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        if (_mailpit is not null)
        {
            await _mailpit.DisposeAsync();
        }

        if (_redis is not null)
        {
            await _redis.DisposeAsync();
        }

        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }
}

public sealed class IdentityApiFactory : WebApplicationFactory<Program>
{
    private readonly string _database;
    private readonly string _redis;
    private readonly string _smtpHost;
    private readonly int _smtpPort;

    public IdentityApiFactory(string database, string redis, string smtpHost, int smtpPort)
    {
        _database = database;
        _redis = redis;
        _smtpHost = smtpHost;
        _smtpPort = smtpPort;
    }

    protected override void ConfigureWebHost(Microsoft.AspNetCore.Hosting.IWebHostBuilder builder)
    {
        builder.UseSetting(WebHostDefaults.EnvironmentKey, "Testing");
        builder.UseSetting("ConnectionStrings:Database", _database);
        builder.UseSetting("ConnectionStrings:Redis", _redis);
        builder.UseSetting("Jwt:Issuer", "scheduly-identity");
        builder.UseSetting("Jwt:Audience", "scheduly-api");
        builder.UseSetting("Jwt:InternalAudience", "scheduly-internal");
        builder.UseSetting("Jwt:SigningKey", "dev-only-scheduly-signing-key-32b!");
        builder.UseSetting("Jwt:AccessTokenMinutes", "15");
        builder.UseSetting("Jwt:InternalTokenMinutes", "5");
        builder.UseSetting("Jwt:RefreshTokenDays", "14");
        builder.UseSetting("Smtp:Host", _smtpHost);
        builder.UseSetting("Smtp:Port", _smtpPort.ToString());
        builder.UseSetting("Smtp:From", "scheduly@localhost");
        builder.UseSetting("RateLimiting:WindowSeconds", "60");
        builder.UseSetting("RateLimiting:RegisterPermitLimit", "20");
        builder.UseSetting("RateLimiting:LoginPermitLimit", "20");
        builder.UseSetting("RateLimiting:ForgotPasswordPermitLimit", "20");
        builder.UseSetting("InternalAuth:Clients:business:Secret", "local-only-business-secret");
        builder.UseSetting("InternalAuth:Clients:business:Scopes:0", "identity.memberships.bind");
        builder.UseSetting("InternalAuth:Clients:probe:Secret", "probe-secret");
        builder.UseSetting("InternalAuth:Clients:probe:Scopes:0", "identity.probe");
    }
}

[CollectionDefinition(Name)]
public sealed class IdentityCollection : ICollectionFixture<IdentityInfra>
{
    public const string Name = "identity";
}
