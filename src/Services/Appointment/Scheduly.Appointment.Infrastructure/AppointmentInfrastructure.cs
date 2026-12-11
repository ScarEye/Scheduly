using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Scheduly.Appointment.Application;
using Scheduly.BuildingBlocks.Application;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Appointment.Infrastructure.Clients;
using Scheduly.Appointment.Infrastructure.Persistence;

namespace Scheduly.Appointment.Infrastructure;

public static class AppointmentInfrastructure
{
    public static IServiceCollection AddAppointmentInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Database is required.");
        }

        services.AddScoped<QueryTenant>();
        services.AddScoped<IQueryTenant>(provider => provider.GetRequiredService<QueryTenant>());
        services.AddDbContext<SchedulyAppointmentDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<IAppointmentRepository, AppointmentRepository>();
        services.AddHttpClient("identity", (_, client) => Configure(client, configuration["Identity:BaseUrl"], "Identity:BaseUrl"));
        services.AddHttpClient("business", (_, client) => Configure(client, configuration["Business:BaseUrl"], "Business:BaseUrl"));
        services.AddHttpClient("employee", (_, client) => Configure(client, configuration["Employee:BaseUrl"], "Employee:BaseUrl"));
        services.AddHttpClient("catalog", (_, client) => Configure(client, configuration["Catalog:BaseUrl"], "Catalog:BaseUrl"));
        services.AddHttpClient("availability", (_, client) => Configure(client, configuration["Availability:BaseUrl"], "Availability:BaseUrl"));
        services.AddSingleton<IInternalTokens, InternalTokens>();
        services.AddScoped<IBookingFacts, HttpBookingFacts>();
        services.AddOutboxDispatcher(configuration);
        return services;
    }

    public static async Task PrepareAppointmentAsync(IServiceProvider services)
    {
        if (!DatabaseMigration.ShouldApply(services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>()))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyAppointmentDbContext>();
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
