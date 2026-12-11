using FluentValidation;
using Microsoft.Extensions.DependencyInjection;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Appointment.Application;

public static class DependencyInjection
{
    public static IServiceCollection AddAppointmentApplication(this IServiceCollection services)
    {
        SchedulyMetrics.Touch();
        services.AddValidatorsFromAssemblyContaining<CreateAppointment>();
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IBookingOverlapGate, PassThroughBookingOverlapGate>();
        services.AddScoped<CreateAppointment>();
        services.AddScoped<ListAppointments>();
        services.AddScoped<GetAppointment>();
        services.AddScoped<GetGuestAppointment>();
        services.AddScoped<CancelAppointment>();
        services.AddScoped<CancelGuestAppointment>();
        services.AddScoped<RescheduleAppointment>();
        services.AddScoped<ChangeAppointmentStatus>();
        services.AddScoped<ListBlockedRanges>();
        return services;
    }
}
