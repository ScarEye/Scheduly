using Microsoft.Extensions.DependencyInjection;

namespace Scheduly.Availability.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddAvailabilityApplication(this IServiceCollection services)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<QueryAvailability>();
        return services;
    }
}
