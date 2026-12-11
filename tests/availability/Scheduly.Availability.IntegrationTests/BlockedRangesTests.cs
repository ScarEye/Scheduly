extern alias appointment;

using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.IdentityModel.Tokens;
using Testcontainers.PostgreSql;

namespace Scheduly.Availability.IntegrationTests;

public sealed class BlockedRangesTests(BlockedRangeFactory factory) : IClassFixture<BlockedRangeFactory>
{
    [Fact]
    public async Task InternalToken_GetsAnEmptyList()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.Internal("appointment.blocks.read"));

        var response = await client.GetAsync($"/internal/businesses/{Guid.NewGuid()}/employees/{Guid.NewGuid()}/blocked-ranges?from=2026-06-15T00:00:00Z&to=2026-06-16T00:00:00Z");
        var body = await response.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("[]", body.Trim());
    }

    [Fact]
    public async Task UserToken_IsRejected()
    {
        using var client = factory.CreateClient();
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", TestJwt.User(Guid.NewGuid(), Guid.NewGuid()));

        var response = await client.GetAsync($"/internal/businesses/{Guid.NewGuid()}/employees/{Guid.NewGuid()}/blocked-ranges?from=2026-06-15T00:00:00Z&to=2026-06-16T00:00:00Z");

        Assert.Equal(HttpStatusCode.Unauthorized, response.StatusCode);
    }
}

public sealed class BlockedRangeFactory : WebApplicationFactory<appointment::Program>, IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;
    private string _connection = "Host=localhost;Port=1;Database=scheduly_appointment;Username=scheduly;Password=scheduly_dev_password";

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await _postgres.StartAsync();
        _connection = _postgres.GetConnectionString();
    }

    public new async Task DisposeAsync()
    {
        await base.DisposeAsync();
        if (_postgres is not null)
        {
            await _postgres.DisposeAsync();
        }
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(WebHostDefaults.EnvironmentKey, "Testing");
        builder.UseSetting("ConnectionStrings:Database", _connection);
        builder.UseSetting("Jwt:Issuer", "scheduly-identity");
        builder.UseSetting("Jwt:Audience", "scheduly-api");
        builder.UseSetting("Jwt:InternalAudience", "scheduly-internal");
        builder.UseSetting("Jwt:SigningKey", TestJwt.SigningKey);
    }
}

public static class TestJwt
{
    public const string SigningKey = "dev-only-scheduly-signing-key-32b!";

    public static string User(Guid userId, Guid businessId)
    {
        return Write(
            [
                new Claim("sub", userId.ToString()),
                new Claim("business_id", businessId.ToString()),
                new Claim("role", "BusinessOwner"),
            ],
            "scheduly-api");
    }

    public static string Internal(string scope) =>
        Write([new Claim("sub", "availability"), new Claim("scope", scope)], "scheduly-internal");

    private static string Write(IEnumerable<Claim> claims, string audience)
    {
        var token = new JwtSecurityToken(
            issuer: "scheduly-identity",
            audience: audience,
            claims: claims,
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(SigningKey)),
                SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
