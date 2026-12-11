using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Application.Internal;
using Scheduly.Identity.Application.Invitations;
using Scheduly.Identity.Infrastructure.Accounts;
using Scheduly.Identity.Infrastructure.Employees;
using Scheduly.Identity.Infrastructure.Internal;
using Scheduly.Identity.Infrastructure.Mail;
using Scheduly.Identity.Infrastructure.Persistence;
using Scheduly.Identity.Infrastructure.RateLimiting;
using Scheduly.Identity.Infrastructure.Seeding;
using Scheduly.Identity.Infrastructure.Tokens;
using StackExchange.Redis;

namespace Scheduly.Identity.Infrastructure;

public static class IdentityInfrastructure
{
    public static IServiceCollection AddIdentityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Database is required.");
        }

        services.AddDbContext<SchedulyIdentityDbContext>(options => options.UseNpgsql(connectionString));
        services.AddIdentity<ApplicationUser, IdentityRole<Guid>>(options =>
            {
                options.User.RequireUniqueEmail = true;
                options.Password.RequiredLength = 8;
                options.Password.RequireDigit = true;
                options.Password.RequireUppercase = true;
                options.Password.RequireLowercase = true;
                options.Password.RequireNonAlphanumeric = false;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddEntityFrameworkStores<SchedulyIdentityDbContext>()
            .AddDefaultTokenProviders();

        services.ConfigureApplicationCookie(options =>
        {
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        services.AddScoped<IUserAccounts, UserAccountStore>();
        services.AddScoped<IMembershipStore, MembershipStore>();
        services.AddScoped<IInvitationStore, InvitationStore>();
        services.AddScoped<IRefreshTokenStore, RefreshTokenStore>();
        services.AddHttpClient<IEmployeeActivation, EmployeeActivationClient>((provider, client) =>
        {
            var baseUrl = provider.GetRequiredService<IConfiguration>()["Employee:BaseUrl"];
            if (!string.IsNullOrWhiteSpace(baseUrl))
            {
                client.BaseAddress = baseUrl.EndsWith('/') ? new Uri(baseUrl) : new Uri(baseUrl + "/");
            }

            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddSingleton<IAccessTokens, JwtAccessTokens>();
        services.AddSingleton<IInternalClients, ConfigurationInternalClients>();
        services.AddSingleton<IOutboundMail, SmtpOutboundMail>();
        services.AddSingleton<IAccountMail, SmtpAccountMail>();
        services.AddSingleton<IConnectionMultiplexer>(_ =>
        {
            var redis = configuration.GetConnectionString("Redis");
            if (string.IsNullOrWhiteSpace(redis))
            {
                throw new InvalidOperationException("ConnectionStrings:Redis is required.");
            }

            return ConnectionMultiplexer.Connect(redis);
        });
        services.AddSingleton<IAuthRateLimiter, RedisAuthRateLimiter>();
        services.AddScoped<PlatformAdminSeeder>();
        return services;
    }

    public static async Task PrepareIdentityAsync(this WebApplication app)
    {
        if (!DatabaseMigration.ShouldApply(app.Configuration, app.Environment))
        {
            return;
        }

        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyIdentityDbContext>();
        await db.Database.MigrateAsync();
        await scope.ServiceProvider.GetRequiredService<PlatformAdminSeeder>().SeedAsync(CancellationToken.None);
    }
}
