using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Scheduly.Business.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddBusinessApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<CreateBusiness>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<CreateBusiness>();
        services.AddScoped<UpdateBusiness>();
        services.AddScoped<ReplaceHours>();
        services.AddScoped<ReplacePolicy>();
        services.AddScoped<GetCurrentBusiness>();
        services.AddScoped<CheckSlug>();
        services.AddScoped<ListBusinesses>();
        services.AddScoped<ChangeBusinessStatus>();
        services.AddScoped<GetBusinessBySlug>();
        services.AddScoped<GetBookingContext>();
        return services;
    }
}
