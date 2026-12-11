namespace Scheduly.Notification.Application;

public enum AppointmentMailKind
{
    Booked,
    Cancelled,
    Rescheduled,
}

public static class MailTemplates
{
    public const string GuestConfirmation = "guest-confirmation";
    public const string BusinessNotice = "business-notice";
    public const string GuestCancellation = "guest-cancellation";
    public const string BusinessCancellation = "business-cancellation";
    public const string GuestReschedule = "guest-reschedule";
    public const string BusinessReschedule = "business-reschedule";
    public const string GuestReminder = "guest-reminder";
}

public static class DeliveryStates
{
    public const string Pending = "pending";
    public const string Sent = "sent";
    public const string Failed = "failed";
    public const string Cancelled = "cancelled";
}

public sealed record NotificationMailSettings(string PublicBaseUrl, int AttemptBudget);

public sealed record AppointmentMailRequest(
    Guid EventId,
    AppointmentMailKind Kind,
    Guid BusinessId,
    Guid AppointmentId,
    string GuestName,
    string GuestEmail,
    string BusinessName,
    string? BusinessEmail,
    string ServiceName,
    string EmployeeName,
    DateTimeOffset VisitStart,
    DateTimeOffset VisitEnd,
    string TimeZoneId,
    int ReminderLeadMinutes,
    string? ManagementToken);

public sealed record RenderedMail(string To, string Subject, string Text, string Html);

public sealed record StoredDelivery(
    Guid Id,
    Guid BusinessId,
    Guid AppointmentId,
    Guid EventId,
    string TemplateKey,
    string DestinationHash,
    string DestinationRedacted,
    string Status,
    int Attempts,
    string? LastErrorCode,
    DateTimeOffset? DueAt,
    int? LeadMinutes,
    string? SensitiveBody,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt);

public sealed record DeliveryStatus(
    Guid Id,
    Guid AppointmentId,
    string TemplateKey,
    string DestinationRedacted,
    string Status,
    int Attempts,
    string? LastErrorCode,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt,
    DateTimeOffset? DueAt);

public interface IAppointmentMailSender
{
    Task SendAsync(RenderedMail mail, CancellationToken cancellationToken);
}

public interface INotificationLog
{
    Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken);

    Task MarkProcessedAsync(Guid eventId, string type, DateTimeOffset processedAt, CancellationToken cancellationToken);

    Task<StoredDelivery?> FindAsync(Guid eventId, string templateKey, CancellationToken cancellationToken);

    Task<StoredDelivery?> FindOpenReminderAsync(Guid appointmentId, int leadMinutes, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredDelivery>> OpenRemindersAsync(Guid appointmentId, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredDelivery>> DueRemindersAsync(DateTimeOffset now, CancellationToken cancellationToken);

    Task<IReadOnlyList<StoredDelivery>> ListAsync(Guid businessId, Guid appointmentId, CancellationToken cancellationToken);

    Task SaveAsync(StoredDelivery delivery, CancellationToken cancellationToken);
}
