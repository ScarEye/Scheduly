using Microsoft.EntityFrameworkCore;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Notification.Application;

namespace Scheduly.Notification.Infrastructure.Persistence;

public sealed class NotificationLog(SchedulyNotificationDbContext db) : INotificationLog
{
    public Task<bool> IsProcessedAsync(Guid eventId, CancellationToken cancellationToken) =>
        db.Inbox.AsNoTracking().AnyAsync(row => row.EventId == eventId, cancellationToken);

    public async Task MarkProcessedAsync(Guid eventId, string type, DateTimeOffset processedAt, CancellationToken cancellationToken)
    {
        db.Inbox.Add(new InboxMessage
        {
            EventId = eventId,
            Type = type,
            ProcessedAt = processedAt,
        });
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsUnique(exception))
        {
            db.ChangeTracker.Clear();
        }
    }

    public async Task<StoredDelivery?> FindAsync(Guid eventId, string templateKey, CancellationToken cancellationToken)
    {
        var row = await db.Deliveries.AsNoTracking().SingleOrDefaultAsync(
            item => item.EventId == eventId && item.TemplateKey == templateKey,
            cancellationToken);
        return row is null ? null : Map(row, includeBody: true);
    }

    public async Task<StoredDelivery?> FindOpenReminderAsync(Guid appointmentId, int leadMinutes, CancellationToken cancellationToken)
    {
        var row = await db.Deliveries.AsNoTracking().SingleOrDefaultAsync(
            item => item.AppointmentId == appointmentId
                && item.LeadMinutes == leadMinutes
                && item.TemplateKey == MailTemplates.GuestReminder
                && item.Status == DeliveryStates.Pending,
            cancellationToken);
        return row is null ? null : Map(row, includeBody: true);
    }

    public async Task<IReadOnlyList<StoredDelivery>> OpenRemindersAsync(Guid appointmentId, CancellationToken cancellationToken)
    {
        var rows = await db.Deliveries.AsNoTracking()
            .Where(item => item.AppointmentId == appointmentId && item.TemplateKey == MailTemplates.GuestReminder && item.Status == DeliveryStates.Pending)
            .ToListAsync(cancellationToken);
        return rows.Select(row => Map(row, includeBody: false)).ToArray();
    }

    public async Task<IReadOnlyList<StoredDelivery>> DueRemindersAsync(DateTimeOffset now, CancellationToken cancellationToken)
    {
        var rows = await db.Deliveries.AsNoTracking()
            .Where(item => item.TemplateKey == MailTemplates.GuestReminder && item.Status == DeliveryStates.Pending && item.DueAt != null && item.DueAt <= now)
            .OrderBy(item => item.DueAt)
            .ToListAsync(cancellationToken);
        return rows.Select(row => Map(row, includeBody: true)).ToArray();
    }

    public async Task<IReadOnlyList<StoredDelivery>> ListAsync(Guid businessId, Guid appointmentId, CancellationToken cancellationToken)
    {
        var rows = await db.Deliveries.AsNoTracking()
            .Where(item => item.BusinessId == businessId && item.AppointmentId == appointmentId)
            .OrderBy(item => item.CreatedAt)
            .ToListAsync(cancellationToken);
        return rows.Select(row => Map(row, includeBody: false)).ToArray();
    }

    public async Task SaveAsync(StoredDelivery delivery, CancellationToken cancellationToken)
    {
        var row = await db.Deliveries.SingleOrDefaultAsync(item => item.Id == delivery.Id, cancellationToken);
        if (row is null)
        {
            row = new DeliveryRow { Id = delivery.Id };
            db.Deliveries.Add(row);
        }

        row.BusinessId = delivery.BusinessId;
        row.AppointmentId = delivery.AppointmentId;
        row.EventId = delivery.EventId;
        row.TemplateKey = delivery.TemplateKey;
        row.DestinationHash = delivery.DestinationHash;
        row.DestinationRedacted = delivery.DestinationRedacted;
        row.Status = delivery.Status;
        row.Attempts = delivery.Attempts;
        row.LastErrorCode = delivery.LastErrorCode;
        row.DueAt = delivery.DueAt;
        row.LeadMinutes = delivery.LeadMinutes;
        row.SensitiveBody = delivery.SensitiveBody;
        row.CreatedAt = delivery.CreatedAt;
        row.SentAt = delivery.SentAt;
        await db.SaveChangesAsync(cancellationToken);
    }

    private static StoredDelivery Map(DeliveryRow row, bool includeBody) => new(
        row.Id,
        row.BusinessId,
        row.AppointmentId,
        row.EventId,
        row.TemplateKey,
        row.DestinationHash,
        row.DestinationRedacted,
        row.Status,
        row.Attempts,
        row.LastErrorCode,
        row.DueAt,
        row.LeadMinutes,
        includeBody ? row.SensitiveBody : null,
        row.CreatedAt,
        row.SentAt);
}
