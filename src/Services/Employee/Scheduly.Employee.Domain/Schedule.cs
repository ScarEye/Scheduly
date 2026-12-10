namespace Scheduly.Employee.Domain;

public readonly record struct LocalInterval(DayOfWeek Day, TimeOnly StartsAt, TimeOnly EndsAt);

public static class LocalIntervalRules
{
    public static bool TryCreate(DayOfWeek day, TimeOnly startsAt, TimeOnly endsAt, out LocalInterval interval, out string error)
    {
        if (startsAt >= endsAt)
        {
            interval = default;
            error = "Start time must be before end time on the same local day.";
            return false;
        }

        interval = new LocalInterval(day, startsAt, endsAt);
        error = string.Empty;
        return true;
    }

    public static bool TryCreateHours(IReadOnlyList<(DayOfWeek Day, TimeOnly StartsAt, TimeOnly EndsAt)> items, out List<LocalInterval> hours, out string error)
    {
        return TryCreateSet(items, onePerDay: true, out hours, out error);
    }

    public static bool TryCreateBreaks(IReadOnlyList<(DayOfWeek Day, TimeOnly StartsAt, TimeOnly EndsAt)> items, out List<LocalInterval> breaks, out string error)
    {
        if (!TryCreateSet(items, onePerDay: false, out breaks, out error))
        {
            return false;
        }

        foreach (var day in breaks.Select(item => item.Day).Distinct())
        {
            var ordered = breaks.Where(item => item.Day == day).OrderBy(item => item.StartsAt).ToArray();
            for (var i = 1; i < ordered.Length; i++)
            {
                if (ordered[i].StartsAt < ordered[i - 1].EndsAt)
                {
                    breaks = [];
                    error = "Breaks on the same day cannot overlap.";
                    return false;
                }
            }
        }

        return true;
    }

    private static bool TryCreateSet(
        IReadOnlyList<(DayOfWeek Day, TimeOnly StartsAt, TimeOnly EndsAt)> items,
        bool onePerDay,
        out List<LocalInterval> intervals,
        out string error)
    {
        intervals = [];
        var seen = new HashSet<DayOfWeek>();
        foreach (var item in items)
        {
            if (onePerDay && !seen.Add(item.Day))
            {
                intervals = [];
                error = "Each day can have one working range.";
                return false;
            }

            if (!TryCreate(item.Day, item.StartsAt, item.EndsAt, out var interval, out error))
            {
                intervals = [];
                return false;
            }

            intervals.Add(interval);
        }

        error = string.Empty;
        return true;
    }
}

public sealed class WeeklyHours
{
    private WeeklyHours()
    {
    }

    public Guid Id { get; private set; }

    public Guid EmployeeId { get; private set; }

    public Guid BusinessId { get; private set; }

    public DayOfWeek Day { get; private set; }

    public TimeOnly StartsAt { get; private set; }

    public TimeOnly EndsAt { get; private set; }

    public static WeeklyHours From(Guid employeeId, Guid businessId, LocalInterval interval)
    {
        return new WeeklyHours
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            BusinessId = businessId,
            Day = interval.Day,
            StartsAt = interval.StartsAt,
            EndsAt = interval.EndsAt,
        };
    }
}

public sealed class BreakPeriod
{
    private BreakPeriod()
    {
    }

    public Guid Id { get; private set; }

    public Guid EmployeeId { get; private set; }

    public Guid BusinessId { get; private set; }

    public DayOfWeek Day { get; private set; }

    public TimeOnly StartsAt { get; private set; }

    public TimeOnly EndsAt { get; private set; }

    public static BreakPeriod From(Guid employeeId, Guid businessId, LocalInterval interval)
    {
        return new BreakPeriod
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            BusinessId = businessId,
            Day = interval.Day,
            StartsAt = interval.StartsAt,
            EndsAt = interval.EndsAt,
        };
    }
}

public sealed class Holiday
{
    private Holiday()
    {
    }

    public Guid Id { get; private set; }

    public Guid EmployeeId { get; private set; }

    public Guid BusinessId { get; private set; }

    public DateOnly Date { get; private set; }

    public string? Name { get; private set; }

    public static bool TryCreateSet(
        Guid employeeId,
        Guid businessId,
        IReadOnlyList<(DateOnly Date, string? Name)> items,
        out List<Holiday> holidays,
        out string error)
    {
        holidays = [];
        var seen = new HashSet<DateOnly>();
        foreach (var item in items)
        {
            if (!seen.Add(item.Date))
            {
                holidays = [];
                error = "Each holiday date can be listed once.";
                return false;
            }

            var name = string.IsNullOrWhiteSpace(item.Name) ? null : item.Name.Trim();
            if (name is not null && name.Length > 80)
            {
                holidays = [];
                error = "Holiday name must be 80 characters or fewer.";
                return false;
            }

            holidays.Add(new Holiday
            {
                Id = Guid.NewGuid(),
                EmployeeId = employeeId,
                BusinessId = businessId,
                Date = item.Date,
                Name = name,
            });
        }

        error = string.Empty;
        return true;
    }
}

public sealed class TimeOffEntry
{
    private TimeOffEntry()
    {
    }

    public Guid Id { get; private set; }

    public Guid EmployeeId { get; private set; }

    public Guid BusinessId { get; private set; }

    public DateTimeOffset StartsAt { get; private set; }

    public DateTimeOffset EndsAt { get; private set; }

    public string? Note { get; private set; }

    public static bool TryCreate(
        Guid employeeId,
        Guid businessId,
        DateTimeOffset startsAt,
        DateTimeOffset endsAt,
        string? note,
        IEnumerable<TimeOffEntry> existing,
        out TimeOffEntry? timeOff,
        out string error)
    {
        timeOff = null;
        if (startsAt >= endsAt)
        {
            error = "Time off must end after it starts.";
            return false;
        }

        var cleaned = string.IsNullOrWhiteSpace(note) ? null : note.Trim();
        if (cleaned is not null && cleaned.Length > 200)
        {
            error = "Time off note must be 200 characters or fewer.";
            return false;
        }

        if (existing.Any(item => startsAt < item.EndsAt && item.StartsAt < endsAt))
        {
            error = "Time off overlaps an existing absence.";
            return false;
        }

        timeOff = new TimeOffEntry
        {
            Id = Guid.NewGuid(),
            EmployeeId = employeeId,
            BusinessId = businessId,
            StartsAt = startsAt,
            EndsAt = endsAt,
            Note = cleaned,
        };
        error = string.Empty;
        return true;
    }
}
