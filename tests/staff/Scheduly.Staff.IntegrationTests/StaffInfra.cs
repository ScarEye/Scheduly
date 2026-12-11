extern alias catalog;
extern alias employee;
extern alias identity;

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Http;
using Scheduly.Identity.Application.Accounts;
using Testcontainers.PostgreSql;
using Testcontainers.Redis;

namespace Scheduly.Staff.IntegrationTests;

public sealed class RecordingMail : IAccountMail
{
    public List<(string Email, string Token)> Invitations { get; } = [];

    public Task SendVerificationAsync(string email, string token, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task SendInvitationAsync(string email, string displayName, string token, CancellationToken cancellationToken)
    {
        Invitations.Add((email, token));
        return Task.CompletedTask;
    }
}

public sealed class StaffHosts
{
    public HttpMessageInvoker? Identity { get; set; }

    public HttpMessageInvoker? Employee { get; set; }

    public HttpMessageInvoker? Catalog { get; set; }

    public HttpMessageInvoker? Resolve(Uri? uri) => uri?.Host switch
    {
        "identity.test" => Identity,
        "employee.test" => Employee,
        "catalog.test" => Catalog,
        _ => null,
    };
}

public sealed class StaffLoopback(StaffHosts hosts) : HttpMessageHandler
{
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        var invoker = hosts.Resolve(request.RequestUri);
        if (invoker is null)
        {
            return new HttpResponseMessage(System.Net.HttpStatusCode.BadGateway);
        }

        var clone = new HttpRequestMessage(request.Method, request.RequestUri);
        foreach (var header in request.Headers)
        {
            clone.Headers.TryAddWithoutValidation(header.Key, header.Value);
        }

        if (request.Content is not null)
        {
            var bytes = await request.Content.ReadAsByteArrayAsync(cancellationToken);
            clone.Content = new ByteArrayContent(bytes);
            foreach (var header in request.Content.Headers)
            {
                clone.Content.Headers.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        return await invoker.SendAsync(clone, cancellationToken);
    }

    protected override void Dispose(bool disposing)
    {
    }
}

public sealed class StaffInfra : IAsyncLifetime
{
    public const string SigningKey = "dev-only-scheduly-signing-key-32b!";

    private PostgreSqlContainer? _postgres;
    private RedisContainer? _redis;
    private EmployeeApiFactory? _employeeApi;
    private readonly List<IAsyncDisposable> _factories = [];

    public RecordingMail Mail { get; } = new();

    public HttpClient Identity { get; private set; } = null!;

    public HttpClient Employee { get; private set; } = null!;

    public HttpClient Catalog { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder("postgres:17-alpine")
            .WithDatabase("postgres")
            .WithUsername("scheduly")
            .WithPassword("scheduly")
            .Build();
        _redis = new RedisBuilder("redis:7-alpine").Build();
        await Task.WhenAll(_postgres.StartAsync(), _redis.StartAsync());
        await _postgres.ExecScriptAsync("""
            CREATE DATABASE scheduly_identity;
            CREATE DATABASE scheduly_employee;
            CREATE DATABASE scheduly_catalog;
            """);

        var hosts = new StaffHosts();
        var connection = _postgres.GetConnectionString();
        var identity = new IdentityApiFactory(Database(connection, "scheduly_identity"), _redis.GetConnectionString(), Mail, hosts);
        var employee = new EmployeeApiFactory(Database(connection, "scheduly_employee"), hosts);
        _employeeApi = employee;
        var catalog = new CatalogApiFactory(Database(connection, "scheduly_catalog"), hosts);
        _factories.Add(identity);
        _factories.Add(employee);
        _factories.Add(catalog);
        Identity = identity.CreateClient();
        Employee = employee.CreateClient();
        Catalog = catalog.CreateClient();
        hosts.Identity = new HttpMessageInvoker(identity.Server.CreateHandler(), disposeHandler: false);
        hosts.Employee = new HttpMessageInvoker(employee.Server.CreateHandler(), disposeHandler: false);
        hosts.Catalog = new HttpMessageInvoker(catalog.Server.CreateHandler(), disposeHandler: false);
    }

    public async Task DisposeAsync()
    {
        Identity.Dispose();
        Employee.Dispose();
        Catalog.Dispose();
        foreach (var factory in _factories)
        {
            await factory.DisposeAsync();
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

    public async Task<bool> ActivationPublishedAsync(Guid employeeId)
    {
        await using var scope = _employeeApi!.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<employee::Scheduly.Employee.Infrastructure.Persistence.SchedulyEmployeeDbContext>();
        var id = employeeId.ToString("D");
        var rows = await db.Set<Scheduly.BuildingBlocks.Messaging.OutboxMessage>()
            .Select(row => new { row.Type, row.Payload })
            .ToListAsync();
        return rows.Any(row =>
            row.Type == "WorkingHoursChanged"
            && row.Payload.Contains(id, StringComparison.Ordinal)
            && row.Payload.Replace(" ", "", StringComparison.Ordinal).Contains("\"active\":true", StringComparison.Ordinal));
    }

    private static string Database(string connectionString, string database)
    {
        var parts = connectionString.Split(';', StringSplitOptions.RemoveEmptyEntries);
        for (var i = 0; i < parts.Length; i++)
        {
            if (parts[i].StartsWith("Database=", StringComparison.OrdinalIgnoreCase))
            {
                parts[i] = "Database=" + database;
            }
        }

        return string.Join(';', parts);
    }
}

public sealed class IdentityApiFactory : WebApplicationFactory<identity::Program>
{
    private readonly string _database;
    private readonly string _redis;
    private readonly RecordingMail _mail;
    private readonly StaffHosts _hosts;

    public IdentityApiFactory(string database, string redis, RecordingMail mail, StaffHosts hosts)
    {
        _database = database;
        _redis = redis;
        _mail = mail;
        _hosts = hosts;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(WebHostDefaults.EnvironmentKey, "Testing");
        builder.UseSetting("ConnectionStrings:Database", _database);
        builder.UseSetting("ConnectionStrings:Redis", _redis);
        builder.UseSetting("Jwt:Issuer", "scheduly-identity");
        builder.UseSetting("Jwt:Audience", "scheduly-api");
        builder.UseSetting("Jwt:InternalAudience", "scheduly-internal");
        builder.UseSetting("Jwt:SigningKey", StaffInfra.SigningKey);
        builder.UseSetting("Jwt:AccessTokenMinutes", "15");
        builder.UseSetting("Jwt:InternalTokenMinutes", "5");
        builder.UseSetting("Jwt:RefreshTokenDays", "14");
        builder.UseSetting("Smtp:Host", "localhost");
        builder.UseSetting("Smtp:Port", "1025");
        builder.UseSetting("Smtp:From", "scheduly@localhost");
        builder.UseSetting("Employee:BaseUrl", "http://employee.test/");
        builder.UseSetting("RateLimiting:WindowSeconds", "60");
        builder.UseSetting("RateLimiting:RegisterPermitLimit", "100");
        builder.UseSetting("RateLimiting:LoginPermitLimit", "100");
        builder.UseSetting("RateLimiting:ForgotPasswordPermitLimit", "100");
        builder.UseSetting("InternalAuth:Clients:business:Secret", "local-only-business-secret");
        builder.UseSetting("InternalAuth:Clients:business:Scopes:0", "identity.memberships.bind");
        builder.UseSetting("InternalAuth:Clients:employee:Secret", "local-only-employee-secret");
        builder.UseSetting("InternalAuth:Clients:employee:Scopes:0", "identity.invitations.send");
        builder.UseSetting("InternalAuth:Clients:employee:Scopes:1", "catalog.assignments.revoke");
        builder.UseSetting("InternalAuth:Clients:catalog:Secret", "local-only-catalog-secret");
        builder.UseSetting("InternalAuth:Clients:catalog:Scopes:0", "employee.directory.read");
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IAccountMail>();
            services.AddSingleton(_mail);
            services.AddSingleton<IAccountMail>(_mail);
            services.ConfigureAll<HttpClientFactoryOptions>(options =>
            {
                options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = new StaffLoopback(_hosts));
            });
        });
    }
}

public sealed class EmployeeApiFactory : WebApplicationFactory<employee::Program>
{
    private readonly string _database;
    private readonly StaffHosts _hosts;

    public EmployeeApiFactory(string database, StaffHosts hosts)
    {
        _database = database;
        _hosts = hosts;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(WebHostDefaults.EnvironmentKey, "Testing");
        builder.UseSetting("ConnectionStrings:Database", _database);
        builder.UseSetting("Jwt:Issuer", "scheduly-identity");
        builder.UseSetting("Jwt:Audience", "scheduly-api");
        builder.UseSetting("Jwt:InternalAudience", "scheduly-internal");
        builder.UseSetting("Jwt:SigningKey", StaffInfra.SigningKey);
        builder.UseSetting("Identity:BaseUrl", "http://identity.test/");
        builder.UseSetting("Identity:ClientId", "employee");
        builder.UseSetting("Identity:ClientSecret", "local-only-employee-secret");
        builder.UseSetting("Identity:InviteScope", "identity.invitations.send");
        builder.UseSetting("Catalog:BaseUrl", "http://catalog.test/");
        builder.UseSetting("Catalog:Scope", "catalog.assignments.revoke");
        builder.ConfigureServices(services =>
        {
            services.ConfigureAll<HttpClientFactoryOptions>(options =>
            {
                options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = new StaffLoopback(_hosts));
            });
        });
    }
}

public sealed class CatalogApiFactory : WebApplicationFactory<catalog::Program>
{
    private readonly string _database;
    private readonly StaffHosts _hosts;

    public CatalogApiFactory(string database, StaffHosts hosts)
    {
        _database = database;
        _hosts = hosts;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(WebHostDefaults.EnvironmentKey, "Testing");
        builder.UseSetting("ConnectionStrings:Database", _database);
        builder.UseSetting("Jwt:Issuer", "scheduly-identity");
        builder.UseSetting("Jwt:Audience", "scheduly-api");
        builder.UseSetting("Jwt:InternalAudience", "scheduly-internal");
        builder.UseSetting("Jwt:SigningKey", StaffInfra.SigningKey);
        builder.UseSetting("Identity:BaseUrl", "http://identity.test/");
        builder.UseSetting("Identity:ClientId", "catalog");
        builder.UseSetting("Identity:ClientSecret", "local-only-catalog-secret");
        builder.UseSetting("Identity:Scope", "employee.directory.read");
        builder.UseSetting("Employee:BaseUrl", "http://employee.test/");
        builder.ConfigureServices(services =>
        {
            services.ConfigureAll<HttpClientFactoryOptions>(options =>
            {
                options.HttpMessageHandlerBuilderActions.Add(handler => handler.PrimaryHandler = new StaffLoopback(_hosts));
            });
        });
    }
}

public static class StaffJwt
{
    public static string User(Guid userId, Guid businessId, string role)
    {
        var claims = new List<System.Security.Claims.Claim>
        {
            new("sub", userId.ToString()),
            new("email", $"{userId:N}@example.com"),
            new("role", role),
            new("business_id", businessId.ToString()),
        };
        return Write(claims, "scheduly-api");
    }

    public static string Internal(string scope)
    {
        return Write(
            [new System.Security.Claims.Claim("sub", "staff-test"), new System.Security.Claims.Claim("scope", scope)],
            "scheduly-internal");
    }

    private static string Write(IEnumerable<System.Security.Claims.Claim> claims, string audience)
    {
        var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(
            issuer: "scheduly-identity",
            audience: audience,
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: new Microsoft.IdentityModel.Tokens.SigningCredentials(
                new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(System.Text.Encoding.UTF8.GetBytes(StaffInfra.SigningKey)),
                Microsoft.IdentityModel.Tokens.SecurityAlgorithms.HmacSha256));
        return new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().WriteToken(token);
    }
}

public static class StaffHttp
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static HttpRequestMessage Send(HttpMethod method, string url, string? token, object? body = null)
    {
        var request = new HttpRequestMessage(method, url);
        if (!string.IsNullOrWhiteSpace(token))
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        }

        if (body is not null)
        {
            request.Content = JsonContent.Create(body, options: Json);
        }

        return request;
    }

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var body = await response.Content.ReadFromJsonAsync<T>(Json);
        return body ?? throw new InvalidOperationException("Empty response.");
    }
}

[CollectionDefinition(Name)]
public sealed class StaffCollection : ICollectionFixture<StaffInfra>
{
    public const string Name = "staff";
}
