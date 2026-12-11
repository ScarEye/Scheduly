using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scheduly.Availability.Application;
using Scheduly.Availability.Infrastructure.Persistence;
using Scheduly.BuildingBlocks.Application;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Contracts.V1;

namespace Scheduly.Availability.Infrastructure;

public static class AvailabilityInfrastructure
{
    public static IServiceCollection AddAvailabilityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Database is required.");
        }

        services.AddScoped<QueryTenant>();
        services.AddScoped<IQueryTenant>(provider => provider.GetRequiredService<QueryTenant>());
        services.AddDbContext<SchedulyAvailabilityDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<ProjectionStore>();
        services.AddSingleton<IInternalTokens, InternalTokens>();
        services.AddHttpClient("identity", (_, client) => Configure(client, configuration["Identity:BaseUrl"], "Identity:BaseUrl"));
        services.AddHttpClient<BusinessScheduleClient>((_, client) => Configure(client, configuration["Business:BaseUrl"], "Business:BaseUrl"));
        services.AddHttpClient<ServiceCatalogClient>((_, client) => Configure(client, configuration["Catalog:BaseUrl"], "Catalog:BaseUrl"));
        services.AddHttpClient<EmployeeCalendarClient>((_, client) => Configure(client, configuration["Employee:BaseUrl"], "Employee:BaseUrl"));
        services.AddHttpClient<BlockedRangeClient>((_, client) => Configure(client, configuration["Appointment:BaseUrl"], "Appointment:BaseUrl"));
        services.AddScoped<IBusinessSchedules, ProjectingBusinessSchedules>();
        services.AddScoped<IServiceCatalog, ProjectingServiceCatalog>();
        services.AddScoped<IEmployeeCalendars, ProjectingEmployeeCalendars>();
        services.AddScoped<IBlockedRanges, ProjectingBlockedRanges>();
        services.AddHttpClient<IBlockHistory, AppointmentBlockHistory>((_, client) => Configure(client, configuration["Appointment:BaseUrl"], "Appointment:BaseUrl"));
        services.AddIntegrationConsumer<AvailabilityProjection>(configuration, IntegrationQueues.Availability, EventNames.Availability);
        return services;
    }

    public static async Task PrepareAvailabilityAsync(IServiceProvider services)
    {
        if (!DatabaseMigration.ShouldApply(services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>()))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyAvailabilityDbContext>();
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
