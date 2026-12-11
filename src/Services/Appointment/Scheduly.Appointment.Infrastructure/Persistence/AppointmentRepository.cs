using Microsoft.EntityFrameworkCore;
using Npgsql;
using Scheduly.Appointment.Application;
using Scheduly.Appointment.Domain;
using Scheduly.BuildingBlocks.Application;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Contracts.V1;

namespace Scheduly.Appointment.Infrastructure.Persistence;

public sealed class AppointmentRepository(SchedulyAppointmentDbContext db, IBookingOverlapGate gate) : IAppointmentRepository
{
    public Task<Result<AppointmentView>> CreateAsync(
        AppointmentBooking booking,
        IReadOnlyList<Guid> candidateEmployeeIds,
        IReadOnlyDictionary<Guid, string> employeeNames,
        string idempotencyKey,
        string payloadFingerprint,
        string rawToken,
        CancellationToken cancellationToken) =>
        RetryAsync(() => CreateOnceAsync(
            booking,
            candidateEmployeeIds,
            employeeNames,
            idempotencyKey,
            payloadFingerprint,
            rawToken,
            cancellationToken));

    private async Task<Result<AppointmentView>> CreateOnceAsync(
        AppointmentBooking booking,
        IReadOnlyList<Guid> candidateEmployeeIds,
        IReadOnlyDictionary<Guid, string> employeeNames,
        string idempotencyKey,
        string payloadFingerprint,
        string rawToken,
        CancellationToken cancellationToken)
    {
        if (candidateEmployeeIds.Count == 0)
        {
            return Result<AppointmentView>.Fail(FailureCodes.Conflict, "That time is no longer available.");
        }

        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        var existing = await db.IdempotencyKeys.SingleOrDefaultAsync(
            row => row.BusinessId == booking.BusinessId && row.IdempotencyKey == idempotencyKey,
            cancellationToken);
        if (existing is not null)
        {
            await transaction.RollbackAsync(cancellationToken);
            return Replay(existing, payloadFingerprint);
        }

        var claimId = Guid.NewGuid();
        var claim = new IdempotencyRecord
        {
            Id = claimId,
            BusinessId = booking.BusinessId,
            IdempotencyKey = idempotencyKey,
            PayloadHash = payloadFingerprint,
            ResponseJson = string.Empty,
            CreatedAt = Utc(booking.CreatedAt),
        };
        db.IdempotencyKeys.Add(claim);
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsUnique(exception))
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            var winner = await db.IdempotencyKeys.AsNoTracking().SingleOrDefaultAsync(
                row => row.BusinessId == booking.BusinessId && row.IdempotencyKey == idempotencyKey,
                cancellationToken);
            return winner is null
                ? Result<AppointmentView>.Fail(FailureCodes.Conflict, "This idempotency key is already in use.")
                : Replay(winner, payloadFingerprint);
        }

        await gate.WaitAsync(cancellationToken);

        for (var index = 0; index < candidateEmployeeIds.Count; index++)
        {
            var employeeId = candidateEmployeeIds[index];
            if (!employeeNames.TryGetValue(employeeId, out var employeeName))
            {
                continue;
            }

            booking.PrepareForEmployee(employeeId, employeeName);
            var savepoint = $"try_{index}";
            await transaction.CreateSavepointAsync(savepoint, cancellationToken);
            db.Appointments.Add(AppointmentMapper.ToRecord(booking));
            foreach (var change in booking.Uncommitted)
            {
                db.History.Add(AppointmentMapper.ToHistory(booking.Id, booking.BusinessId, change));
            }

            OutboxWriter.Add(db, new AppointmentBooked(
                Guid.Empty,
                booking.BusinessId,
                booking.Id,
                employeeId,
                booking.BlockedStart,
                booking.BlockedEnd,
                booking.CreatedAt,
                Notice(booking, rawToken)), booking.CreatedAt);

            try
            {
                await db.SaveChangesAsync(cancellationToken);
                var view = AppointmentViews.From(booking, rawToken);
                claim.ResponseJson = AppointmentViews.Serialize(view);
                claim.AppointmentId = booking.Id;
                await db.SaveChangesAsync(cancellationToken);
                await transaction.CommitAsync(cancellationToken);
                booking.MarkPersisted();
                return Result<AppointmentView>.Success(view);
            }
            catch (DbUpdateException exception) when (PostgresErrors.IsExclusion(exception))
            {
                await transaction.RollbackToSavepointAsync(savepoint, cancellationToken);
                db.ChangeTracker.Clear();
                claim = await db.IdempotencyKeys.SingleAsync(row => row.Id == claimId, cancellationToken);
            }
        }

        await transaction.RollbackAsync(cancellationToken);
        return Result<AppointmentView>.Fail(FailureCodes.Conflict, "That time is no longer available.");
    }

    public async Task<AppointmentBooking?> FindAsync(Guid businessId, Guid appointmentId, CancellationToken cancellationToken)
    {
        var row = await db.Appointments.AsNoTracking().SingleOrDefaultAsync(
            appointment => appointment.Id == appointmentId && appointment.BusinessId == businessId,
            cancellationToken);
        return row is null ? null : AppointmentMapper.ToDomain(row);
    }

    public async Task<AppointmentBooking?> FindByTokenAsync(string rawToken, CancellationToken cancellationToken)
    {
        byte[] hash;
        try
        {
            hash = GuestTokens.Hash(rawToken);
        }
        catch (ArgumentException)
        {
            return null;
        }

        var row = await db.Appointments.AsNoTracking().SingleOrDefaultAsync(appointment => appointment.TokenHash == hash, cancellationToken);
        return row is null ? null : AppointmentMapper.ToDomain(row);
    }

    public async Task<IReadOnlyList<AppointmentBooking>> ListAsync(
        Guid businessId,
        DateTimeOffset from,
        DateTimeOffset to,
        Guid? employeeId,
        Guid? serviceId,
        CancellationToken cancellationToken)
    {
        var rangeStart = Utc(from);
        var rangeEnd = Utc(to);
        var query = db.Appointments.AsNoTracking().Where(appointment =>
            appointment.BusinessId == businessId && appointment.VisitStart < rangeEnd && appointment.VisitEnd > rangeStart);
        if (employeeId is Guid employee)
        {
            query = query.Where(appointment => appointment.EmployeeId == employee);
        }

        if (serviceId is Guid service)
        {
            query = query.Where(appointment => appointment.ServiceId == service);
        }

        var rows = await query.OrderBy(appointment => appointment.VisitStart).ThenBy(appointment => appointment.EmployeeId).ToListAsync(cancellationToken);
        return rows.Select(AppointmentMapper.ToDomain).ToArray();
    }

    public Task<Result> SaveAsync(AppointmentBooking booking, CancellationToken cancellationToken) =>
        RetryAsync(() => SaveOnceAsync(booking, cancellationToken));

    private async Task<Result> SaveOnceAsync(AppointmentBooking booking, CancellationToken cancellationToken)
    {
        var row = await db.Appointments.SingleOrDefaultAsync(
            appointment => appointment.Id == booking.Id && appointment.BusinessId == booking.BusinessId,
            cancellationToken);
        if (row is null)
        {
            return Result.Fail(FailureCodes.NotFound, "Appointment was not found.");
        }

        AppointmentMapper.Copy(booking, row);
        foreach (var change in booking.Uncommitted)
        {
            db.History.Add(AppointmentMapper.ToHistory(booking.Id, booking.BusinessId, change));
            if (change.Status == AppointmentStatus.Cancelled)
            {
                OutboxWriter.Add(db, new AppointmentCancelled(
                    Guid.Empty,
                    booking.BusinessId,
                    booking.Id,
                    booking.EmployeeId,
                    change.ChangedAt,
                    Notice(booking, null)), change.ChangedAt);
            }
            else if (change.PreviousVisitStart is not null)
            {
                OutboxWriter.Add(db, new AppointmentRescheduled(
                    Guid.Empty,
                    booking.BusinessId,
                    booking.Id,
                    booking.EmployeeId,
                    booking.BlockedStart,
                    booking.BlockedEnd,
                    change.ChangedAt,
                    Notice(booking, null)), change.ChangedAt);
            }
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            booking.MarkPersisted();
            return Result.Success();
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsExclusion(exception))
        {
            db.ChangeTracker.Clear();
            return Result.Fail(FailureCodes.Conflict, "That time is no longer available.");
        }
    }

    public async Task<IReadOnlyList<BlockedWindow>> BlockedRangesAsync(
        Guid businessId,
        Guid employeeId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var rangeStart = Utc(from);
        var rangeEnd = Utc(to);
        var rows = await db.Appointments.AsNoTracking()
            .Where(appointment => appointment.BusinessId == businessId
                && appointment.EmployeeId == employeeId
                && appointment.Status != "cancelled"
                && appointment.BlockedStart < rangeEnd
                && appointment.BlockedEnd > rangeStart)
            .OrderBy(appointment => appointment.BlockedStart)
            .Select(appointment => new BlockedWindow(appointment.BlockedStart, appointment.BlockedEnd))
            .ToListAsync(cancellationToken);
        return rows;
    }

    public async Task<IReadOnlyList<BlockSnapshot>> BlockSnapshotAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        var rows = await db.Appointments.AsNoTracking()
            .Where(appointment => appointment.BusinessId == businessId
                && appointment.EmployeeId == employeeId
                && appointment.Status != "cancelled")
            .OrderBy(appointment => appointment.BlockedStart)
            .Select(appointment => new BlockSnapshot(appointment.Id, appointment.BlockedStart, appointment.BlockedEnd))
            .ToListAsync(cancellationToken);
        return rows;
    }

    private static Result<AppointmentView> Replay(IdempotencyRecord existing, string payloadFingerprint)
    {
        if (!IdempotencyPayloads.Same(existing.PayloadHash, payloadFingerprint))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Conflict, "This idempotency key was already used for a different request.");
        }

        if (string.IsNullOrWhiteSpace(existing.ResponseJson))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Conflict, "This idempotency key is already in use.");
        }

        var view = AppointmentViews.Deserialize(existing.ResponseJson);
        return view is null
            ? Result<AppointmentView>.Fail(FailureCodes.Dependency, "The stored booking response could not be read.")
            : Result<AppointmentView>.Success(view);
    }

    private async Task<T> RetryAsync<T>(Func<Task<T>> action)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                return await action();
            }
            catch (Exception exception) when (attempt < 3 && PostgresErrors.IsTransient(exception))
            {
                db.ChangeTracker.Clear();
            }
        }
    }

    private static DateTimeOffset Utc(DateTimeOffset value) => value.ToUniversalTime();

    private static AppointmentNotice Notice(AppointmentBooking booking, string? token) => new(
        booking.CustomerName,
        booking.CustomerEmail,
        booking.BusinessName,
        booking.BusinessContactEmail,
        booking.ServiceName,
        booking.EmployeeName,
        booking.VisitStart,
        booking.VisitEnd,
        booking.TimeZoneId,
        booking.ReminderLeadMinutes,
        token);
}

internal static class PostgresErrors
{
    public static bool IsUnique(DbUpdateException exception) => Has(exception, "23505");

    public static bool IsExclusion(DbUpdateException exception) => Has(exception, "23P01");

    public static bool IsTransient(Exception exception)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres && postgres.SqlState is "40P01" or "40001")
            {
                return true;
            }
        }

        return false;
    }

    private static bool Has(Exception exception, string state)
    {
        for (Exception? current = exception; current is not null; current = current.InnerException)
        {
            if (current is PostgresException postgres && postgres.SqlState == state)
            {
                return true;
            }
        }

        return false;
    }
}

internal static class AppointmentMapper
{
    public static AppointmentRecord ToRecord(AppointmentBooking booking)
    {
        var row = new AppointmentRecord { Id = booking.Id };
        Copy(booking, row);
        row.BusinessId = booking.BusinessId;
        row.ServiceId = booking.ServiceId;
        row.ServiceName = booking.ServiceName;
        row.CustomerName = booking.CustomerName;
        row.CustomerEmail = booking.CustomerEmail;
        row.CustomerPhone = booking.CustomerPhone;
        row.DurationMode = booking.DurationMode;
        row.CatalogDurationMinutes = booking.CatalogDurationMinutes;
        row.MinimumMinutes = booking.MinimumMinutes;
        row.MaximumMinutes = booking.MaximumMinutes;
        row.StepMinutes = booking.StepMinutes;
        row.BufferBeforeMinutes = booking.BufferBeforeMinutes;
        row.BufferAfterMinutes = booking.BufferAfterMinutes;
        row.PriceMode = booking.PriceMode;
        row.Currency = booking.Currency;
        row.CancelCutoffHours = booking.CancelCutoffHours;
        row.RescheduleCutoffHours = booking.RescheduleCutoffHours;
        row.MinimumNoticeMinutes = booking.MinimumNoticeMinutes;
        row.MaximumAdvanceDays = booking.MaximumAdvanceDays;
        row.SlotGridMinutes = booking.SlotGridMinutes;
        row.TimeZoneId = booking.TimeZoneId;
        row.BusinessName = booking.BusinessName;
        row.BusinessContactEmail = booking.BusinessContactEmail;
        row.ReminderLeadMinutes = booking.ReminderLeadMinutes;
        row.Channel = BookingChannels.ToName(booking.Channel);
        row.TokenHash = booking.TokenHash;
        row.CreatedAt = Utc(booking.CreatedAt);
        return row;
    }

    public static void Copy(AppointmentBooking booking, AppointmentRecord row)
    {
        row.EmployeeId = booking.EmployeeId;
        row.EmployeeName = booking.EmployeeName;
        row.Status = AppointmentStatusNames.ToName(booking.Status);
        row.VisitStart = Utc(booking.VisitStart);
        row.VisitEnd = Utc(booking.VisitEnd);
        row.BlockedStart = Utc(booking.BlockedStart);
        row.BlockedEnd = Utc(booking.BlockedEnd);
        row.DurationMinutes = booking.DurationMinutes;
        row.AmountMinor = booking.AmountMinor;
        row.OverrideActorId = booking.OverrideActorId;
        row.OverrideReason = booking.OverrideReason;
    }

    public static AppointmentBooking ToDomain(AppointmentRecord row)
    {
        if (!AppointmentStatusNames.TryParse(row.Status, out var status) || !BookingChannels.TryParse(row.Channel, out var channel))
        {
            throw new InvalidOperationException("Stored appointment status or channel is not recognized.");
        }

        return AppointmentBooking.Rehydrate(
            row.Id,
            row.BusinessId,
            row.EmployeeId,
            row.EmployeeName,
            row.ServiceId,
            row.ServiceName,
            status,
            row.CustomerName,
            row.CustomerEmail,
            row.CustomerPhone,
            row.VisitStart,
            row.VisitEnd,
            row.BlockedStart,
            row.BlockedEnd,
            row.DurationMode,
            row.DurationMinutes,
            row.CatalogDurationMinutes,
            row.MinimumMinutes,
            row.MaximumMinutes,
            row.StepMinutes,
            row.BufferBeforeMinutes,
            row.BufferAfterMinutes,
            row.PriceMode,
            row.AmountMinor,
            row.Currency,
            row.CancelCutoffHours,
            row.RescheduleCutoffHours,
            row.MinimumNoticeMinutes,
            row.MaximumAdvanceDays,
            row.SlotGridMinutes,
            row.TimeZoneId,
            channel,
            row.OverrideActorId,
            row.OverrideReason,
            row.TokenHash,
            row.CreatedAt,
            row.BusinessName,
            row.BusinessContactEmail,
            row.ReminderLeadMinutes);
    }

    public static AppointmentHistoryRecord ToHistory(Guid appointmentId, Guid businessId, AppointmentChange change) => new()
    {
        Id = change.Id,
        AppointmentId = appointmentId,
        BusinessId = businessId,
        Status = AppointmentStatusNames.ToName(change.Status),
        VisitStart = Utc(change.VisitStart),
        VisitEnd = Utc(change.VisitEnd),
        PreviousVisitStart = change.PreviousVisitStart is DateTimeOffset previousStart ? Utc(previousStart) : null,
        PreviousVisitEnd = change.PreviousVisitEnd is DateTimeOffset previousEnd ? Utc(previousEnd) : null,
        ChangedAt = Utc(change.ChangedAt),
        Channel = BookingChannels.ToName(change.Channel),
        ActorId = change.ActorId,
        Reason = change.Reason,
    };

    private static DateTimeOffset Utc(DateTimeOffset value) => value.ToUniversalTime();
}
