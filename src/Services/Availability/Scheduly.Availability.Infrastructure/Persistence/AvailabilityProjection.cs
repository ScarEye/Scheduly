using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Scheduly.BuildingBlocks.Application;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Contracts.V1;
using Scheduly.Availability.Infrastructure;

namespace Scheduly.Availability.Infrastructure.Persistence;

public sealed class AvailabilityProjection : IIntegrationHandler
{
    private static readonly JsonSerializerOptions Json = EventJson.Options;
    private readonly SchedulyAvailabilityDbContext db;
    private readonly TimeProvider time;
    private readonly IBlockHistory? history;

    public AvailabilityProjection(SchedulyAvailabilityDbContext db, TimeProvider time)
        : this(db, time, null)
    {
    }

    public AvailabilityProjection(SchedulyAvailabilityDbContext db, TimeProvider time, IBlockHistory? history)
    {
        this.db = db;
        this.time = time;
        this.history = history;
    }

    public async Task HandleAsync(IntegrationEventEnvelope envelope, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Inbox.Add(new InboxMessage
        {
            EventId = envelope.EventId,
            Type = envelope.Type,
            ProcessedAt = time.GetUtcNow(),
        });

        try
        {
            await ApplyAsync(envelope, cancellationToken);
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsUnique(exception))
        {
            db.ChangeTracker.Clear();
            await transaction.RollbackAsync(cancellationToken);
        }
    }

    private async Task ApplyAsync(IntegrationEventEnvelope envelope, CancellationToken cancellationToken)
    {
        switch (envelope.Type)
        {
            case EventNames.OpeningHoursChanged:
                await ApplyHoursAsync(EventJson.ReadPayload<OpeningHoursChanged>(envelope), cancellationToken);
                break;
            case EventNames.BookingPolicyChanged:
                await ApplyPolicyAsync(EventJson.ReadPayload<BookingPolicyChanged>(envelope), cancellationToken);
                break;
            case EventNames.BusinessSuspended:
                await ApplyStatusAsync(EventJson.ReadPayload<BusinessSuspended>(envelope).BusinessId, false, envelope.OccurredAt, cancellationToken);
                break;
            case EventNames.BusinessReactivated:
                await ApplyStatusAsync(EventJson.ReadPayload<BusinessReactivated>(envelope).BusinessId, true, envelope.OccurredAt, cancellationToken);
                break;
            case EventNames.WorkingHoursChanged:
                await ApplyScheduleAsync(EventJson.ReadPayload<WorkingHoursChanged>(envelope), cancellationToken);
                break;
            case EventNames.TimeOffChanged:
                await ApplyScheduleAsync(EventJson.ReadPayload<TimeOffChanged>(envelope), cancellationToken);
                break;
            case EventNames.EmployeeDeactivated:
                await ApplyInactiveAsync(EventJson.ReadPayload<EmployeeDeactivated>(envelope), cancellationToken);
                break;
            case EventNames.ServiceChanged:
                await ApplyServiceAsync(EventJson.ReadPayload<ServiceChanged>(envelope), cancellationToken);
                break;
            case EventNames.ServiceAssignmentChanged:
                await ApplyAssignmentsAsync(EventJson.ReadPayload<ServiceAssignmentChanged>(envelope), cancellationToken);
                break;
            case EventNames.AppointmentBooked:
                await ApplyBlockAsync(EventJson.ReadPayload<AppointmentBooked>(envelope), remove: false, cancellationToken);
                break;
            case EventNames.AppointmentRescheduled:
                var moved = EventJson.ReadPayload<AppointmentRescheduled>(envelope);
                await ApplyBlockAsync(new AppointmentBooked(moved.EventId, moved.BusinessId, moved.AppointmentId, moved.EmployeeId, moved.BlockedStart, moved.BlockedEnd, moved.OccurredAt), remove: false, cancellationToken);
                break;
            case EventNames.AppointmentCancelled:
                var cancelled = EventJson.ReadPayload<AppointmentCancelled>(envelope);
                await ApplyBlockAsync(new AppointmentBooked(cancelled.EventId, cancelled.BusinessId, cancelled.AppointmentId, cancelled.EmployeeId, default, default, cancelled.OccurredAt), remove: true, cancellationToken);
                break;
        }
    }

    private async Task<ProjectedBusiness> BusinessAsync(Guid businessId, CancellationToken cancellationToken)
    {
        var row = await db.Businesses.SingleOrDefaultAsync(item => item.BusinessId == businessId, cancellationToken);
        if (row is not null)
        {
            return row;
        }

        row = new ProjectedBusiness { BusinessId = businessId };
        db.Businesses.Add(row);
        return row;
    }

    private async Task ApplyHoursAsync(OpeningHoursChanged payload, CancellationToken cancellationToken)
    {
        var row = await BusinessAsync(payload.BusinessId, cancellationToken);
        if (row.HoursAt is DateTimeOffset seen && seen > payload.OccurredAt)
        {
            return;
        }

        row.TimeZoneId = payload.TimeZoneId;
        row.HoursJson = JsonSerializer.Serialize(payload.Hours, Json);
        row.HoursKnown = true;
        row.HoursAt = payload.OccurredAt;
        if (row.StatusAt is null || row.StatusAt <= payload.OccurredAt)
        {
            row.AcceptsBookings = payload.AcceptsBookings;
            row.StatusAt = payload.OccurredAt;
        }
    }

    private async Task ApplyPolicyAsync(BookingPolicyChanged payload, CancellationToken cancellationToken)
    {
        var row = await BusinessAsync(payload.BusinessId, cancellationToken);
        if (row.PolicyAt is DateTimeOffset seen && seen > payload.OccurredAt)
        {
            return;
        }

        row.TimeZoneId = string.IsNullOrWhiteSpace(row.TimeZoneId) ? payload.TimeZoneId : row.TimeZoneId;
        row.MinimumNoticeMinutes = payload.MinimumNoticeMinutes;
        row.MaximumAdvanceDays = payload.MaximumAdvanceDays;
        row.SlotGridMinutes = payload.SlotGridMinutes;
        row.PolicyKnown = true;
        row.PolicyAt = payload.OccurredAt;
        if (row.StatusAt is null || row.StatusAt <= payload.OccurredAt)
        {
            row.AcceptsBookings = payload.AcceptsBookings;
            row.StatusAt = payload.OccurredAt;
        }
    }

    private async Task ApplyStatusAsync(Guid businessId, bool accepts, DateTimeOffset occurredAt, CancellationToken cancellationToken)
    {
        var row = await BusinessAsync(businessId, cancellationToken);
        if (row.StatusAt is DateTimeOffset seen && seen > occurredAt)
        {
            return;
        }

        row.AcceptsBookings = accepts;
        row.StatusAt = occurredAt;
    }

    private async Task ApplyScheduleAsync(WorkingHoursChanged payload, CancellationToken cancellationToken)
    {
        await ApplyScheduleAsync(payload.BusinessId, payload.EmployeeId, payload.Active, payload.WeeklyHours, payload.Breaks, payload.Holidays, payload.TimeOff, payload.OccurredAt, cancellationToken);
    }

    private async Task ApplyScheduleAsync(TimeOffChanged payload, CancellationToken cancellationToken)
    {
        await ApplyScheduleAsync(payload.BusinessId, payload.EmployeeId, payload.Active, payload.WeeklyHours, payload.Breaks, payload.Holidays, payload.TimeOff, payload.OccurredAt, cancellationToken);
    }

    private async Task ApplyScheduleAsync(
        Guid businessId,
        Guid employeeId,
        bool active,
        IReadOnlyList<LocalIntervalDto> weeklyHours,
        IReadOnlyList<LocalIntervalDto> breaks,
        IReadOnlyList<string> holidays,
        IReadOnlyList<TimeOffDto> timeOff,
        DateTimeOffset occurredAt,
        CancellationToken cancellationToken)
    {
        var row = await EmployeeAsync(businessId, employeeId, cancellationToken);
        if (row.ScheduleAt is null || row.ScheduleAt <= occurredAt)
        {
            row.WeeklyHoursJson = JsonSerializer.Serialize(weeklyHours, Json);
            row.BreaksJson = JsonSerializer.Serialize(breaks, Json);
            row.HolidaysJson = JsonSerializer.Serialize(holidays, Json);
            row.TimeOffJson = JsonSerializer.Serialize(timeOff, Json);
            row.ScheduleKnown = true;
            row.ScheduleAt = occurredAt;
        }

        if (row.ActiveAt is null || row.ActiveAt <= occurredAt)
        {
            row.Active = active;
            row.ActiveAt = occurredAt;
        }
    }

    private async Task ApplyInactiveAsync(EmployeeDeactivated payload, CancellationToken cancellationToken)
    {
        var row = await EmployeeAsync(payload.BusinessId, payload.EmployeeId, cancellationToken);
        if (row.ActiveAt is DateTimeOffset seen && seen > payload.OccurredAt)
        {
            return;
        }

        row.Active = false;
        row.ActiveAt = payload.OccurredAt;
    }

    private async Task<ProjectedEmployee> EmployeeAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        var row = await db.Employees.SingleOrDefaultAsync(item => item.EmployeeId == employeeId, cancellationToken);
        if (row is not null)
        {
            return row;
        }

        row = new ProjectedEmployee { EmployeeId = employeeId, BusinessId = businessId };
        db.Employees.Add(row);
        return row;
    }

    private async Task ApplyServiceAsync(ServiceChanged payload, CancellationToken cancellationToken)
    {
        var row = await ServiceAsync(payload.BusinessId, payload.ServiceId, cancellationToken);
        if (row.TimingAt is null || row.TimingAt <= payload.OccurredAt)
        {
            row.Active = payload.Active;
            row.Flexible = string.Equals(payload.DurationMode, "Flexible", StringComparison.OrdinalIgnoreCase);
            row.FixedMinutes = payload.DurationMinutes;
            row.MinimumMinutes = payload.MinMinutes;
            row.MaximumMinutes = payload.MaxMinutes;
            row.StepMinutes = payload.StepMinutes;
            row.BufferBeforeMinutes = payload.BufferBeforeMinutes;
            row.BufferAfterMinutes = payload.BufferAfterMinutes;
            row.TimingKnown = true;
            row.TimingAt = payload.OccurredAt;
        }

        if (row.AssignmentsAt is null || row.AssignmentsAt <= payload.OccurredAt)
        {
            row.EmployeeIdsJson = JsonSerializer.Serialize(payload.EmployeeIds, Json);
            row.AssignmentsAt = payload.OccurredAt;
        }
    }

    private async Task ApplyAssignmentsAsync(ServiceAssignmentChanged payload, CancellationToken cancellationToken)
    {
        var row = await ServiceAsync(payload.BusinessId, payload.ServiceId, cancellationToken);
        if (row.AssignmentsAt is DateTimeOffset seen && seen > payload.OccurredAt)
        {
            return;
        }

        row.EmployeeIdsJson = JsonSerializer.Serialize(payload.EmployeeIds, Json);
        row.AssignmentsAt = payload.OccurredAt;
    }

    private async Task<ProjectedService> ServiceAsync(Guid businessId, Guid serviceId, CancellationToken cancellationToken)
    {
        var row = await db.Services.SingleOrDefaultAsync(item => item.ServiceId == serviceId, cancellationToken);
        if (row is not null)
        {
            return row;
        }

        row = new ProjectedService { ServiceId = serviceId, BusinessId = businessId };
        db.Services.Add(row);
        return row;
    }

    private async Task ApplyBlockAsync(AppointmentBooked payload, bool remove, CancellationToken cancellationToken)
    {
        var existing = await db.Blocks.SingleOrDefaultAsync(item => item.AppointmentId == payload.AppointmentId, cancellationToken);
        await EnsureStreamAsync(payload.BusinessId, payload.EmployeeId, cancellationToken);
        if (existing is not null && (existing.BusinessId != payload.BusinessId || existing.EmployeeId != payload.EmployeeId))
        {
            await EnsureStreamAsync(existing.BusinessId, existing.EmployeeId, cancellationToken);
        }

        existing = await db.Blocks.SingleOrDefaultAsync(item => item.AppointmentId == payload.AppointmentId, cancellationToken);
        if (existing is not null && existing.OccurredAt > payload.OccurredAt)
        {
            return;
        }

        if (remove)
        {
            if (existing is not null)
            {
                db.Blocks.Remove(existing);
            }

            return;
        }

        var row = existing ?? new ProjectedBlock { AppointmentId = payload.AppointmentId };
        if (existing is null)
        {
            db.Blocks.Add(row);
        }

        row.BusinessId = payload.BusinessId;
        row.EmployeeId = payload.EmployeeId;
        row.BlockedStart = payload.BlockedStart;
        row.BlockedEnd = payload.BlockedEnd;
        row.OccurredAt = payload.OccurredAt;
    }

    private async Task EnsureStreamAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        var stream = await db.BlockStreams.SingleOrDefaultAsync(item => item.BusinessId == businessId && item.EmployeeId == employeeId, cancellationToken);
        if (stream is { Copied: true } || history is null)
        {
            return;
        }

        Result<IReadOnlyList<BlockSeed>> listed;
        try
        {
            listed = await history.ListAsync(businessId, employeeId, cancellationToken);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return;
        }

        if (!listed.IsSuccess || listed.Value is null)
        {
            return;
        }

        foreach (var seed in listed.Value)
        {
            var row = await db.Blocks.SingleOrDefaultAsync(item => item.AppointmentId == seed.AppointmentId, cancellationToken);
            if (row is not null)
            {
                continue;
            }

            db.Blocks.Add(new ProjectedBlock
            {
                AppointmentId = seed.AppointmentId,
                BusinessId = businessId,
                EmployeeId = employeeId,
                BlockedStart = seed.Start,
                BlockedEnd = seed.End,
                OccurredAt = DateTimeOffset.UnixEpoch,
            });
        }

        if (stream is null)
        {
            db.BlockStreams.Add(new BlockStream { BusinessId = businessId, EmployeeId = employeeId, Copied = true });
            return;
        }

        stream.Copied = true;
    }
}
