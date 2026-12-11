using System.IdentityModel.Tokens.Jwt;
using Xunit;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.IdentityModel.Tokens;
using Scheduly.Notification.Infrastructure.Persistence;
using Testcontainers.PostgreSql;

namespace Scheduly.Notification.IntegrationTests;

public sealed class NotificationIsolationTests(NotificationInfra infra) : IClassFixture<NotificationInfra>
{
    [Fact]
    public async Task Other_business_cannot_list_deliveries()
    {
        var businessA = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa");
        var businessB = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbbbb");
        var appointmentId = Guid.NewGuid();
        const string email = "ada.guest@example.com";
        const string token = "mgmt-token-should-not-leak";

        await using (var scope = infra.Factory.Services.CreateAsyncScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<SchedulyNotificationDbContext>();
            db.Deliveries.Add(new DeliveryRow
            {
                Id = Guid.NewGuid(),
                BusinessId = businessA,
                AppointmentId = appointmentId,
                EventId = Guid.NewGuid(),
                TemplateKey = "guest-confirmation",
                DestinationHash = "hash",
                DestinationRedacted = "a***@example.com",
                Status = "sent",
                Attempts = 1,
                SensitiveBody = $"{email} {token}",
                CreatedAt = DateTimeOffset.Parse("2026-06-01T08:00:00Z"),
            });
            await db.SaveChangesAsync();
        }

        using var ownerA = infra.Factory.CreateClient();
        ownerA.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", NotificationJwt.User(businessA));
        using var ownerB = infra.Factory.CreateClient();
        ownerB.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", NotificationJwt.User(businessB));

        var hidden = await ownerB.GetAsync($"/api/notifications/appointments/{appointmentId}");
        var hiddenBody = await hidden.Content.ReadAsStringAsync();
        var visible = await ownerA.GetAsync($"/api/notifications/appointments/{appointmentId}");
        var visibleBody = await visible.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.OK, hidden.StatusCode);
        Assert.Equal("[]", hiddenBody.Trim());
        Assert.DoesNotContain(email, hiddenBody, StringComparison.Ordinal);
        Assert.DoesNotContain(token, hiddenBody, StringComparison.Ordinal);
        Assert.Equal(HttpStatusCode.OK, visible.StatusCode);
        Assert.Contains("guest-confirmation", visibleBody, StringComparison.Ordinal);
        Assert.DoesNotContain(email, visibleBody, StringComparison.Ordinal);
        Assert.DoesNotContain(token, visibleBody, StringComparison.Ordinal);
    }
}

public sealed class NotificationInfra : IAsyncLifetime
{
    private PostgreSqlContainer? _postgres;

    public NotificationApiFactory Factory { get; private set; } = null!;

    public async Task InitializeAsync()
    {
        _postgres = new PostgreSqlBuilder("postgres:17-alpine").Build();
        await _postgres.StartAsync();
        Factory = new NotificationApiFactory(_postgres.GetConnectionString());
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

public sealed class NotificationApiFactory : WebApplicationFactory<Program>
{
    public const string SigningKey = "dev-only-scheduly-signing-key-32b!";

    private readonly string _database;

    public NotificationApiFactory(string database) => _database = database;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting(WebHostDefaults.EnvironmentKey, "Testing");
        builder.UseSetting("ConnectionStrings:Database", _database);
        builder.UseSetting("Jwt:Issuer", "scheduly-identity");
        builder.UseSetting("Jwt:Audience", "scheduly-api");
        builder.UseSetting("Jwt:InternalAudience", "scheduly-internal");
        builder.UseSetting("Jwt:SigningKey", SigningKey);
        builder.UseSetting("Notifications:ReminderPollSeconds", "3600");
        builder.UseSetting("Notifications:PublicBaseUrl", "http://localhost/manage");
        builder.UseSetting("Smtp:Host", "localhost");
        builder.UseSetting("Smtp:Port", "1025");
        builder.UseSetting("Smtp:From", "scheduly@localhost");
    }
}

public static class NotificationJwt
{
    public static string User(Guid businessId)
    {
        var token = new JwtSecurityToken(
            issuer: "scheduly-identity",
            audience: "scheduly-api",
            claims:
            [
                new Claim("sub", Guid.NewGuid().ToString()),
                new Claim("business_id", businessId.ToString()),
                new Claim("role", "BusinessOwner"),
            ],
            notBefore: DateTime.UtcNow.AddMinutes(-1),
            expires: DateTime.UtcNow.AddMinutes(15),
            signingCredentials: new SigningCredentials(
                new SymmetricSecurityKey(Encoding.UTF8.GetBytes(NotificationApiFactory.SigningKey)),
                SecurityAlgorithms.HmacSha256));
        return new JwtSecurityTokenHandler().WriteToken(token);
    }
}
