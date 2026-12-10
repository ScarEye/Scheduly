using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Scheduly.Availability.Application;

namespace Scheduly.Availability.Infrastructure;

public static class AvailabilityInfrastructure
{
    public static IServiceCollection AddAvailabilityInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddSingleton<IInternalTokens, InternalTokens>();
        services.AddHttpClient("identity", (_, client) => Configure(client, configuration["Identity:BaseUrl"], "Identity:BaseUrl"));
        services.AddHttpClient<IBusinessSchedules, BusinessScheduleClient>((_, client) => Configure(client, configuration["Business:BaseUrl"], "Business:BaseUrl"));
        services.AddHttpClient<IServiceCatalog, ServiceCatalogClient>((_, client) => Configure(client, configuration["Catalog:BaseUrl"], "Catalog:BaseUrl"));
        services.AddHttpClient<IEmployeeCalendars, EmployeeCalendarClient>((_, client) => Configure(client, configuration["Employee:BaseUrl"], "Employee:BaseUrl"));
        services.AddHttpClient<IBlockedRanges, BlockedRangeClient>((_, client) => Configure(client, configuration["Appointment:BaseUrl"], "Appointment:BaseUrl"));
        return services;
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
