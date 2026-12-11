using Microsoft.Extensions.Logging;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Notification.Application;

public sealed class AppointmentNotifier(
    INotificationLog log,
    IAppointmentMailSender sender,
    ILogger<AppointmentNotifier> logger,
    TimeProvider time,
    NotificationMailSettings settings)
{
    public Task IgnoreAsync(Guid eventId, string type, CancellationToken cancellationToken) =>
        log.MarkProcessedAsync(eventId, type, time.GetUtcNow(), cancellationToken);

    public async Task HandleAsync(AppointmentMailRequest request, int completedAttempts, CancellationToken cancellationToken)
    {
        if (await log.IsProcessedAsync(request.EventId, cancellationToken))
        {
            return;
        }

        if (request.Kind is AppointmentMailKind.Cancelled or AppointmentMailKind.Rescheduled)
        {
            await CancelRemindersAsync(request.AppointmentId, cancellationToken);
        }

        var (guestTemplate, businessTemplate) = Templates(request.Kind);
        await SendAsync(request, guestTemplate, request.GuestEmail, request.Kind == AppointmentMailKind.Booked, completedAttempts, cancellationToken);
        if (!string.IsNullOrWhiteSpace(request.BusinessEmail))
        {
            await SendAsync(request, businessTemplate, request.BusinessEmail, includeToken: false, completedAttempts, cancellationToken);
        }

        if (request.Kind is AppointmentMailKind.Booked or AppointmentMailKind.Rescheduled)
        {
            await ScheduleReminderAsync(request, cancellationToken);
        }

        await log.MarkProcessedAsync(request.EventId, request.Kind.ToString(), time.GetUtcNow(), cancellationToken);
    }

    public async Task DispatchDueRemindersAsync(CancellationToken cancellationToken)
    {
        var due = await log.DueRemindersAsync(time.GetUtcNow(), cancellationToken);
        foreach (var reminder in due)
        {
            try
            {
                await SendStoredAsync(reminder, cancellationToken);
            }
            catch (InvalidOperationException)
            {
            }
        }
    }

    private async Task SendAsync(
        AppointmentMailRequest request,
        string templateKey,
        string? to,
        bool includeToken,
        int completedAttempts,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(to))
        {
            return;
        }

        var existing = await log.FindAsync(request.EventId, templateKey, cancellationToken);
        if (existing is { Status: DeliveryStates.Sent or DeliveryStates.Cancelled })
        {
            return;
        }

        var rendered = existing?.SensitiveBody is string packed
            ? MessageComposer.Unpack(packed)
            : MessageComposer.Render(templateKey, request, includeToken ? request.ManagementToken : null, settings.PublicBaseUrl, to.Trim());
        var delivery = existing ?? NewDelivery(request, templateKey, to, rendered, dueAt: null, leadMinutes: null);
        if (existing is null)
        {
            await log.SaveAsync(delivery, cancellationToken);
        }

        await DeliverAsync(delivery, rendered, completedAttempts + 1, cancellationToken);
    }

    private async Task ScheduleReminderAsync(AppointmentMailRequest request, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(request.GuestEmail))
        {
            return;
        }

        var lead = request.ReminderLeadMinutes > 0 ? request.ReminderLeadMinutes : AppointmentBookingLead.DefaultMinutes;
        var due = request.VisitStart.AddMinutes(-lead);
        if (due <= time.GetUtcNow())
        {
            return;
        }

        var open = await log.FindOpenReminderAsync(request.AppointmentId, lead, cancellationToken);
        if (open is not null)
        {
            return;
        }

        var rendered = MessageComposer.Render(
            MailTemplates.GuestReminder,
            request,
            request.Kind == AppointmentMailKind.Booked ? request.ManagementToken : null,
            settings.PublicBaseUrl,
            request.GuestEmail.Trim());
        await log.SaveAsync(NewDelivery(request, MailTemplates.GuestReminder, request.GuestEmail, rendered, due, lead), cancellationToken);
    }

    private async Task CancelRemindersAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        var open = await log.OpenRemindersAsync(appointmentId, cancellationToken);
        foreach (var reminder in open)
        {
            await log.SaveAsync(reminder with { Status = DeliveryStates.Cancelled, SensitiveBody = null }, cancellationToken);
        }
    }

    private async Task SendStoredAsync(StoredDelivery delivery, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(delivery.SensitiveBody))
        {
            await log.SaveAsync(delivery with { Status = DeliveryStates.Failed, LastErrorCode = "missing_body", SensitiveBody = null }, cancellationToken);
            Log(delivery.TemplateKey, delivery.AppointmentId, delivery.BusinessId, DeliveryStates.Failed);
            return;
        }

        var rendered = MessageComposer.Unpack(delivery.SensitiveBody);
        await DeliverAsync(delivery, rendered, delivery.Attempts + 1, cancellationToken);
    }

    private async Task DeliverAsync(StoredDelivery delivery, RenderedMail rendered, int attempt, CancellationToken cancellationToken)
    {
        try
        {
            await sender.SendAsync(rendered, cancellationToken);
            await log.SaveAsync(delivery with
            {
                Status = DeliveryStates.Sent,
                Attempts = attempt,
                LastErrorCode = null,
                SensitiveBody = null,
                SentAt = time.GetUtcNow(),
            }, cancellationToken);
            Log(delivery.TemplateKey, delivery.AppointmentId, delivery.BusinessId, DeliveryStates.Sent);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            var dead = attempt >= settings.AttemptBudget;
            await log.SaveAsync(delivery with
            {
                Status = dead ? DeliveryStates.Failed : DeliveryStates.Pending,
                Attempts = attempt,
                LastErrorCode = "smtp_failed",
                SensitiveBody = dead ? null : MessageComposer.Pack(rendered),
            }, cancellationToken);
            Log(delivery.TemplateKey, delivery.AppointmentId, delivery.BusinessId, dead ? DeliveryStates.Failed : DeliveryStates.Pending);
            throw new InvalidOperationException("SMTP send failed.");
        }
    }

    private StoredDelivery NewDelivery(AppointmentMailRequest request, string templateKey, string to, RenderedMail rendered, DateTimeOffset? dueAt, int? leadMinutes) =>
        new(
            Guid.NewGuid(),
            request.BusinessId,
            request.AppointmentId,
            request.EventId,
            templateKey,
            MailAddresses.Hash(to),
            MailAddresses.Redact(to),
            DeliveryStates.Pending,
            0,
            null,
            dueAt,
            leadMinutes,
            MessageComposer.Pack(rendered),
            time.GetUtcNow(),
            null);

    private void Log(string templateKey, Guid appointmentId, Guid businessId, string status)
    {
        if (status == DeliveryStates.Failed)
        {
            SchedulyMetrics.NotificationFailures.Add(1);
        }

        logger.LogInformation(
            "Appointment mail {TemplateKey} for appointment {AppointmentId} in business {BusinessId} is {Status}.",
            templateKey,
            appointmentId,
            businessId,
            status);
    }

    private static (string Guest, string Business) Templates(AppointmentMailKind kind) => kind switch
    {
        AppointmentMailKind.Booked => (MailTemplates.GuestConfirmation, MailTemplates.BusinessNotice),
        AppointmentMailKind.Cancelled => (MailTemplates.GuestCancellation, MailTemplates.BusinessCancellation),
        AppointmentMailKind.Rescheduled => (MailTemplates.GuestReschedule, MailTemplates.BusinessReschedule),
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}

public static class AppointmentBookingLead
{
    public const int DefaultMinutes = 24 * 60;
}
