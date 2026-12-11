using System.Globalization;
using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Scheduly.Availability.Application;
using Scheduly.Availability.Domain;
using Scheduly.Contracts.V1;

namespace Scheduly.Availability.Infrastructure.Persistence;

public sealed class ProjectionStore(SchedulyAvailabilityDbContext db)
{
    private static readonly JsonSerializerOptions Json = EventJsonOptions();

    public async Task<BusinessDay?> TryBusinessAsync(Guid businessId, CancellationToken cancellationToken)
    {
        try
        {
            var row = await db.Businesses.AsNoTracking().SingleOrDefaultAsync(item => item.BusinessId == businessId, cancellationToken);
            if (row is not { HoursKnown: true, PolicyKnown: true } || !TryHours(row.HoursJson, out var hours))
            {
                return null;
            }

            return new BusinessDay(row.TimeZoneId, row.AcceptsBookings, row.MinimumNoticeMinutes, row.MaximumAdvanceDays, row.SlotGridMinutes, hours);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    public async Task<ServiceDefinition?> TryServiceAsync(Guid businessId, Guid serviceId, CancellationToken cancellationToken)
    {
        try
        {
            var row = await db.Services.AsNoTracking().SingleOrDefaultAsync(item => item.ServiceId == serviceId && item.BusinessId == businessId, cancellationToken);
            if (row is not { TimingKnown: true })
            {
                return null;
            }

            var employees = JsonSerializer.Deserialize<List<Guid>>(row.EmployeeIdsJson, Json) ?? [];
            return new ServiceDefinition(
                row.Active,
                row.Flexible,
                row.FixedMinutes,
                row.MinimumMinutes,
                row.MaximumMinutes,
                row.StepMinutes,
                row.BufferBeforeMinutes,
                row.BufferAfterMinutes,
                employees);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    public async Task<EmployeeCalendar?> TryEmployeeAsync(Guid businessId, Guid employeeId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        try
        {
            var row = await db.Employees.AsNoTracking().SingleOrDefaultAsync(item => item.EmployeeId == employeeId && item.BusinessId == businessId, cancellationToken);
            if (row is null)
            {
                return null;
            }

            if (!row.Active)
            {
                return new EmployeeCalendar(employeeId, false, [], [], [], []);
            }

            if (!row.ScheduleKnown || !TryHours(row.WeeklyHoursJson, out var hours) || !TryHours(row.BreaksJson, out var breaks))
            {
                return null;
            }

            var holidays = JsonSerializer.Deserialize<List<string>>(row.HolidaysJson, Json) ?? [];
            var dates = new List<DateOnly>();
            foreach (var holiday in holidays)
            {
                if (!DateOnly.TryParseExact(holiday, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                {
                    return null;
                }

                dates.Add(date);
            }

            var absences = JsonSerializer.Deserialize<List<TimeOffDto>>(row.TimeOffJson, Json) ?? [];
            var timeOff = absences
                .Where(item => item.StartsAt < to && from < item.EndsAt)
                .Select(item => new TimeRange(item.StartsAt, item.EndsAt))
                .ToArray();
            return new EmployeeCalendar(employeeId, true, hours, breaks, dates, timeOff);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    public async Task<IReadOnlyList<TimeRange>?> TryBlocksAsync(Guid businessId, Guid employeeId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        try
        {
            var covered = await db.BlockStreams.AsNoTracking().AnyAsync(
                item => item.BusinessId == businessId && item.EmployeeId == employeeId && item.Copied,
                cancellationToken);
            if (!covered)
            {
                return null;
            }

            var rows = await db.Blocks.AsNoTracking()
                .Where(item => item.BusinessId == businessId && item.EmployeeId == employeeId && item.BlockedStart < to && item.BlockedEnd > from)
                .OrderBy(item => item.BlockedStart)
                .Select(item => new TimeRange(item.BlockedStart, item.BlockedEnd))
                .ToListAsync(cancellationToken);
            return rows;
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            return null;
        }
    }

    private static bool TryHours(string json, out IReadOnlyList<LocalHours> hours)
    {
        hours = [];
        var rows = JsonSerializer.Deserialize<List<LocalIntervalDto>>(json, Json);
        if (rows is null)
        {
            return false;
        }

        var mapped = new List<LocalHours>();
        foreach (var row in rows)
        {
            if (!Enum.TryParse<DayOfWeek>(row.Day, ignoreCase: true, out var day)
                || !TimeOnly.TryParseExact(row.StartsAt, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
                || !TimeOnly.TryParseExact(row.EndsAt, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
            {
                return false;
            }

            mapped.Add(new LocalHours(day, start, end));
        }

        hours = mapped;
        return true;
    }

    private static JsonSerializerOptions EventJsonOptions() => Scheduly.BuildingBlocks.Messaging.EventJson.Options;
}
