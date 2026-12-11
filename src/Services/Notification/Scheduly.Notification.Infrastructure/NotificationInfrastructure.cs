using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Scheduly.BuildingBlocks.Application;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Contracts.V1;
using Scheduly.Notification.Application;
using Scheduly.Notification.Infrastructure.Mail;
using Scheduly.Notification.Infrastructure.Messaging;
using Scheduly.Notification.Infrastructure.Persistence;

namespace Scheduly.Notification.Infrastructure;

public static class NotificationInfrastructure
{
    public static IServiceCollection AddNotificationInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Database");
        if (string.IsNullOrWhiteSpace(connectionString))
        {
            throw new InvalidOperationException("ConnectionStrings:Database is required.");
        }

        services.AddScoped<QueryTenant>();
        services.AddScoped<IQueryTenant>(provider => provider.GetRequiredService<QueryTenant>());
        services.AddDbContext<SchedulyNotificationDbContext>(options => options.UseNpgsql(connectionString));
        services.AddScoped<INotificationLog, NotificationLog>();
        services.TryAddSingleton(TimeProvider.System);
        services.AddSingleton(new NotificationMailSettings(
            configuration["Notifications:PublicBaseUrl"] ?? "http://localhost:5173/manage",
            DeliveryRetry.Budget));
        services.AddSingleton<IOutboundMail, SmtpOutboundMail>();
        services.AddSingleton<IAppointmentMailSender, AppointmentSmtpMail>();
        services.AddSingleton<DeadLetterReplay>();
        services.AddHostedService<ReminderScheduler>();
        services.AddIntegrationConsumer<AppointmentMailHandler>(
            configuration,
            NotificationQueues.Appointments,
            [EventNames.AppointmentBooked, EventNames.AppointmentCancelled, EventNames.AppointmentRescheduled]);
        return services;
    }

    public static async Task PrepareNotificationAsync(IServiceProvider services)
    {
        if (!DatabaseMigration.ShouldApply(services.GetRequiredService<IConfiguration>(), services.GetRequiredService<IHostEnvironment>()))
        {
            return;
        }

        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<SchedulyNotificationDbContext>();
        await db.Database.MigrateAsync();
    }
}
