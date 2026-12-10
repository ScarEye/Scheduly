using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Scheduly.Employee.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddEmployeeApplication(this IServiceCollection services)
    {
        services.AddValidatorsFromAssemblyContaining<InviteEmployee>();
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<InviteEmployee>();
        services.AddScoped<ListEmployees>();
        services.AddScoped<GetEmployee>();
        services.AddScoped<UpdateEmployee>();
        services.AddScoped<ReplaceSchedule>();
        services.AddScoped<AddTimeOff>();
        services.AddScoped<RemoveTimeOff>();
        services.AddScoped<DeactivateEmployee>();
        services.AddScoped<ActivateInvitedEmployee>();
        services.AddScoped<ListEmployeesInternal>();
        services.AddScoped<GetEmployeeInternal>();
        services.AddScoped<GetCalendar>();
        return services;
    }
}
