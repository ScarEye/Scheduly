using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Employee.Application;
using Scheduly.Employee.Infrastructure.Catalog;
using Scheduly.Employee.Infrastructure.Identity;
using Scheduly.Employee.Infrastructure.Persistence;

namespace Scheduly.Employee.Infrastructure;

public static class EmployeeInfrastructure
{
    public static IServiceCollection AddEmployeeInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Database is required.");
        }

        services.AddDbContext<SchedulyEmployeeDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IEmployeeRepository, EmployeeRepository>();
        services.AddScoped<IEmployeeChangeLog, EmployeeChangeLog>();
        services.AddOutboxDispatcher(configuration);
        services.AddHttpClient("identity", (_, client) => Configure(client, configuration["Identity:BaseUrl"], "Identity:BaseUrl"));
        services.AddHttpClient<IIdentityInvitations, IdentityInvitationClient>((_, client) => Configure(client, configuration["Identity:BaseUrl"], "Identity:BaseUrl"));
        services.AddHttpClient<ICatalogAssignments, CatalogAssignmentClient>((_, client) => Configure(client, configuration["Catalog:BaseUrl"], "Catalog:BaseUrl"));
        return services;
    }

    public static async Task PrepareEmployeeAsync(IServiceProvider services)
    {
        if (!DatabaseMigration.ShouldApply(services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>()))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyEmployeeDbContext>();
        await db.Database.MigrateAsync();
    }

    private static void Configure(HttpClient client, string? baseUrl, string settingName)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new InvalidOperationException($"{settingName} is required.");
        }

        client.BaseAddress = baseUrl.EndsWith('/') ? new Uri(baseUrl) : new Uri(baseUrl + "/");
        client.Timeout = TimeSpan.FromSeconds(10);
    }
}
