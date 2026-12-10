using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Scheduly.Catalog.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddCatalogApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<CreateService>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<CreateService>();
        services.AddScoped<UpdateService>();
        services.AddScoped<ListServices>();
        services.AddScoped<GetService>();
        services.AddScoped<AssignEmployee>();
        services.AddScoped<UnassignEmployee>();
        services.AddScoped<RemoveEmployeeAssignments>();
        services.AddScoped<GetServiceInternal>();
        return services;
    }
}
