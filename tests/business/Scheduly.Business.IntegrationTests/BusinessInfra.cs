using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;
using Scheduly.Business.Application;
using Testcontainers.PostgreSql;

namespace Scheduly.Business.IntegrationTests;

public sealed class RecordingDirectory : IIdentityDirectory
{
    public List<(Guid UserId, Guid BusinessId)> Binds { get; } = [];

    public bool FailNext { get; set; }

    public Task BindOwnerAsync(Guid userId, Guid businessId, CancellationToken cancellationToken)
    {
        if (FailNext)
        {
            FailNext = false;
            throw new InvalidOperationException("Identity did not accept the owner.");
        }

        Binds.Add((userId, businessId));
        return Task.CompletedTask;
    }
}

public sealed class BusinessInfra : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;

    public BusinessApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await _postgres.StartAsync();
        Factory = new BusinessApiFactory(_postgres.GetConnectionString());
    }

    public async Task DisposeAsync()
    {
        if (Factory is not null)
        {
            await Factory.DisposeAsync();
        }

        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }
}

public sealed class BusinessApiFactory : WebApplicationFactory<Program>
{
    public const string SigningKey = "dev-only-scheduly-signing-key-32b!";

    private readonly string _database;

    public BusinessApiFactory(string database) => _database = database;

    public RecordingDirectory Directory { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(WebHostDefaults.EnvironmentKey, "Testing");
        builder.UseSetting("ConnectionStrings:Database", _database);
        builder.UseSetting("Jwt:Issuer", "scheduly-identity");
        builder.UseSetting("Jwt:Audience", "scheduly-api");
        builder.UseSetting("Jwt:InternalAudience", "scheduly-internal");
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("Identity:BaseUrl", "http://identity.test/");
        builder.UseSetting("Identity:ClientId", "business");
        builder.UseSetting("Identity:ClientSecret", "local-only-business-secret");
        builder.UseSetting("Identity:Scope", "identity.memberships.bind");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IIdentityDirectory>();
            services.AddSingleton<IIdentityDirectory>(Directory);
        });
    }
}

public static class TestJwt
{
    public static string User(Guid userId, Guid? businessId = null, string? role = null)
    {
        var claims = new List<Claim>
        {
            new("sub", userId.ToString()),
            new("email", $"{userId:N}@example.com"),
        };
        if (!string.IsNullOrWhiteSpace(role))
        {
            claims.Add(new Claim("role", role));
        }

        if (businessId is Guid tenant)
        {
            claims.Add(new Claim("business_id", tenant.ToString()));
        }

        return Write(claims, "scheduly-api");
    }

    public static string Internal(string scope)
    {
        return Write([new Claim("sub", "availability"), new Claim("scope", scope)], "scheduly-internal");
    }

    private static string Write(IEnumerable<Claim> claims, string audience)
    {
        var token = new JwtSecurityToken(
            issuer: "scheduly-identity",
            audience: audience,
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(BusinessApiFactory.SigningKey)),
                SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}

[CollectionDefinition(Name)]
public sealed class BusinessCollection : ICollectionFixture<BusinessInfra>
{
    public const string Name = "business";
}
