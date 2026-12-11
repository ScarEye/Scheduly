using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Catalog.Application;
using Scheduly.Catalog.Infrastructure.Employees;
using Scheduly.Catalog.Infrastructure.Messaging;
using Scheduly.Catalog.Infrastructure.Persistence;
using Scheduly.Contracts.V1;

namespace Scheduly.Catalog.Infrastructure;

public static class CatalogInfrastructure
{
    public static IServiceCollection AddCatalogInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Database is required.");
        }

        services.AddDbContext<SchedulyCatalogDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IServiceRepository, ServiceRepository>();
        services.AddScoped<ICatalogChangeLog, CatalogChangeLog>();
        services.AddOutboxDispatcher(configuration);
        services.AddIntegrationConsumer<EmployeeDeactivatedHandler>(configuration, IntegrationQueues.Catalog, [EventNames.EmployeeDeactivated]);
        services.AddHttpClient("identity", (_, client) =>
        {
            var baseUrl = configuration["Identity:BaseUrl"];
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new InvalidOperationException("Identity:BaseUrl is required.");
            }

            client.BaseAddress = baseUrl.EndsWith('/') ? new Uri(baseUrl) : new Uri(baseUrl + "/");
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        services.AddHttpClient<IEmployeeDirectory, EmployeeDirectoryClient>((_, client) =>
        {
            var baseUrl = configuration["Employee:BaseUrl"];
            if (string.IsNullOrWhiteSpace(baseUrl))
            {
                throw new InvalidOperationException("Employee:BaseUrl is required.");
            }

            client.BaseAddress = baseUrl.EndsWith('/') ? new Uri(baseUrl) : new Uri(baseUrl + "/");
            client.Timeout = TimeSpan.FromSeconds(10);
        });
        return services;
    }

    public static async Task PrepareCatalogAsync(IServiceProvider services)
    {
        if (!DatabaseMigration.ShouldApply(services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>()))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyCatalogDbContext>();
        await db.Database.MigrateAsync();
    }
}
