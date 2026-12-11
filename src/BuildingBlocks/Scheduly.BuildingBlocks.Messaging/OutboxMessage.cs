using Microsoft.EntityFrameworkCore;
using Scheduly.Contracts.V1;

namespace Scheduly.BuildingBlocks.Messaging;

public sealed class OutboxMessage
{
    public Guid Id { get; set; }

    public string Type { get; set; } = string.Empty;

    public int Version { get; set; }

    public string Payload { get; set; } = string.Empty;

    public string? CorrelationId { get; set; }

    public DateTimeOffset OccurredAt { get; set; }

    public DateTimeOffset CreatedAt { get; set; }

    public DateTimeOffset? PublishedAt { get; set; }

    public int Attempts { get; set; }

    public DateTimeOffset NextAttemptAt { get; set; }

    public DateTimeOffset? LeaseUntil { get; set; }

    public string? LastError { get; set; }
}

public static class OutboxModel
{
    public static void Configure(ModelBuilder builder)
    {
        builder.Entity<OutboxMessage>(entity =>
        {
            entity.ToTable("outbox_message");
            entity.HasKey(row => row.Id);
            entity.Property(row => row.Id).ValueGeneratedNever();
            entity.Property(row => row.Type).HasMaxLength(200).IsRequired();
            entity.Property(row => row.Version).IsRequired();
            entity.Property(row => row.Payload).HasColumnType("jsonb").IsRequired();
            entity.Property(row => row.CorrelationId).HasMaxLength(128);
            entity.Property(row => row.OccurredAt).HasColumnType("timestamptz");
            entity.Property(row => row.CreatedAt).HasColumnType("timestamptz");
            entity.Property(row => row.PublishedAt).HasColumnType("timestamptz");
            entity.Property(row => row.NextAttemptAt).HasColumnType("timestamptz");
            entity.Property(row => row.LeaseUntil).HasColumnType("timestamptz");
            entity.Property(row => row.LastError).HasMaxLength(2000);
            entity.HasIndex(row => new { row.PublishedAt, row.NextAttemptAt });
        });
    }
}

public static class OutboxWriter
{
    public static Guid Add<T>(DbContext db, T body, DateTimeOffset occurredAt)
    {
        var eventId = Guid.NewGuid();
        db.Set<OutboxMessage>().Add(new OutboxMessage
        {
            Id = eventId,
            Type = typeof(T).Name,
            Version = EventVersions.Current,
            Payload = EventJson.Serialize(WithEventId(body, eventId)),
            CorrelationId = Correlation.Current,
            OccurredAt = occurredAt,
            CreatedAt = occurredAt,
            NextAttemptAt = occurredAt,
        });
        return eventId;
    }

    public static void RemoveUnpublished(DbContext db, IReadOnlyCollection<Guid> eventIds)
    {
        if (eventIds.Count == 0)
        {
            return;
        }

        var pending = db.Set<OutboxMessage>().Where(row => eventIds.Contains(row.Id) && row.PublishedAt == null);
        db.RemoveRange(pending);
    }

    private static object WithEventId<T>(T body, Guid eventId) => body switch
    {
        BusinessSuspended value => value with { EventId = eventId },
        BusinessReactivated value => value with { EventId = eventId },
        OpeningHoursChanged value => value with { EventId = eventId },
        BookingPolicyChanged value => value with { EventId = eventId },
        EmployeeDeactivated value => value with { EventId = eventId },
        WorkingHoursChanged value => value with { EventId = eventId },
        TimeOffChanged value => value with { EventId = eventId },
        ServiceChanged value => value with { EventId = eventId },
        ServiceAssignmentChanged value => value with { EventId = eventId },
        AppointmentBooked value => value with { EventId = eventId },
        AppointmentCancelled value => value with { EventId = eventId },
        AppointmentRescheduled value => value with { EventId = eventId },
        _ => throw new InvalidOperationException($"Unsupported integration event {typeof(T).Name}."),
    };
}
