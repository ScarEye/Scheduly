using Microsoft.Extensions.DependencyInjection;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Notification.Application;

public sealed class ListAppointmentDeliveries(INotificationLog log)
{
    public async Task<IReadOnlyList<DeliveryStatus>> ExecuteAsync(Guid businessId, Guid appointmentId, CancellationToken cancellationToken)
    {
        var rows = await log.ListAsync(businessId, appointmentId, cancellationToken);
        return rows.Select(row => new DeliveryStatus(
            row.Id,
            row.AppointmentId,
            row.TemplateKey,
            row.DestinationRedacted,
            row.Status,
            row.Attempts,
            row.LastErrorCode,
            row.CreatedAt,
            row.SentAt,
            row.DueAt)).ToArray();
    }
}

public static class NotificationApplication
{
    public static IServiceCollection AddNotificationApplication(this IServiceCollection services)
    {
        SchedulyMetrics.Touch();
        services.AddScoped<AppointmentNotifier>();
        services.AddScoped<ListAppointmentDeliveries>();
        return services;
    }
}
