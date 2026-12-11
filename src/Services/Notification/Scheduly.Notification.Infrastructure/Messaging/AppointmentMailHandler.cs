using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Contracts.V1;
using Scheduly.Notification.Application;

namespace Scheduly.Notification.Infrastructure.Messaging;

public sealed class AppointmentMailHandler(AppointmentNotifier notifier) : IIntegrationHandler
{
    public Task HandleAsync(IntegrationEventEnvelope envelope, CancellationToken cancellationToken)
    {
        var request = Map(envelope);
        return request is null
            ? notifier.IgnoreAsync(envelope.EventId, envelope.Type, cancellationToken)
            : notifier.HandleAsync(request, IntegrationAttempt.Current, cancellationToken);
    }

    private static AppointmentMailRequest? Map(IntegrationEventEnvelope envelope)
    {
        switch (envelope.Type)
        {
            case EventNames.AppointmentBooked:
                var booked = EventJson.ReadPayload<AppointmentBooked>(envelope);
                return booked.Notice is null ? null : Request(envelope.EventId, AppointmentMailKind.Booked, booked.BusinessId, booked.AppointmentId, booked.Notice);
            case EventNames.AppointmentCancelled:
                var cancelled = EventJson.ReadPayload<AppointmentCancelled>(envelope);
                return cancelled.Notice is null ? null : Request(envelope.EventId, AppointmentMailKind.Cancelled, cancelled.BusinessId, cancelled.AppointmentId, cancelled.Notice);
            case EventNames.AppointmentRescheduled:
                var moved = EventJson.ReadPayload<AppointmentRescheduled>(envelope);
                return moved.Notice is null ? null : Request(envelope.EventId, AppointmentMailKind.Rescheduled, moved.BusinessId, moved.AppointmentId, moved.Notice);
            default:
                return null;
        }
    }

    private static AppointmentMailRequest Request(Guid eventId, AppointmentMailKind kind, Guid businessId, Guid appointmentId, AppointmentNotice notice) =>
        new(
            eventId,
            kind,
            businessId,
            appointmentId,
            notice.GuestName,
            notice.GuestEmail,
            notice.BusinessName,
            notice.BusinessEmail,
            notice.ServiceName,
            notice.EmployeeName,
            notice.VisitStart,
            notice.VisitEnd,
            notice.TimeZoneId,
            notice.ReminderLeadMinutes,
            notice.ManagementToken);
}
