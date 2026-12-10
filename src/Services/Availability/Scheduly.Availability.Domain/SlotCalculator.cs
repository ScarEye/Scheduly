using System.Globalization;

namespace Scheduly.Availability.Domain;

public readonly record struct TimeRange(DateTimeOffset Start, DateTimeOffset End);

public readonly record struct LocalHours(DayOfWeek Day, TimeOnly StartsAt, TimeOnly EndsAt);

public sealed record BusinessDay(
    string TimeZoneId,
    bool AcceptsBookings,
    int MinimumNoticeMinutes,
    int MaximumAdvanceDays,
    int SlotGridMinutes,
    IReadOnlyList<LocalHours> OpeningHours);

public sealed record ServiceDefinition(
    bool Active,
    bool Flexible,
    int? FixedMinutes,
    int? MinimumMinutes,
    int? MaximumMinutes,
    int? StepMinutes,
    int BufferBeforeMinutes,
    int BufferAfterMinutes,
    IReadOnlyList<Guid> EmployeeIds);

public sealed record EmployeeDay(
    Guid EmployeeId,
    bool Active,
    bool Assigned,
    IReadOnlyList<LocalHours> WeeklyHours,
    IReadOnlyList<LocalHours> Breaks,
    IReadOnlyList<DateOnly> Holidays,
    IReadOnlyList<TimeRange> TimeOff,
    IReadOnlyList<TimeRange> BlockedRanges);

public sealed record SlotOffer(
    DateTimeOffset Start,
    DateTimeOffset End,
    string LocalStart,
    int DurationMinutes,
    IReadOnlyList<Guid> EmployeeIds);

public static class DurationSelection
{
    public static bool TrySelect(
        ServiceDefinition service,
        int? requestedMinutes,
        out int durationMinutes,
        out string error)
    {
        durationMinutes = 0;
        if (!service.Flexible)
        {
            if (service.FixedMinutes is not int fixedMinutes || fixedMinutes <= 0)
            {
                error = "A fixed service requires a positive duration.";
                return false;
            }

            if (requestedMinutes is int requested && requested != fixedMinutes)
            {
                error = "Duration does not match the fixed service.";
                return false;
            }

            durationMinutes = fixedMinutes;
            error = string.Empty;
            return true;
        }

        if (requestedMinutes is not int minutes)
        {
            error = "A flexible service requires a duration.";
            return false;
        }

        if (service.MinimumMinutes is not int minimum || service.MaximumMinutes is not int maximum || service.StepMinutes is not int step)
        {
            error = "Flexible duration is incomplete.";
            return false;
        }

        if (minutes < minimum || minutes > maximum || (minutes - minimum) % step != 0)
        {
            error = "Duration is not on the flexible grid.";
            return false;
        }

        durationMinutes = minutes;
        error = string.Empty;
        return true;
    }
}

public static class LocalClock
{
    public static bool TryGetZone(string? timeZoneId, out TimeZoneInfo zone)
    {
        zone = TimeZoneInfo.Utc;
        if (string.IsNullOrWhiteSpace(timeZoneId))
        {
            return false;
        }

        return TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out zone!);
    }

    public static IReadOnlyList<DateTimeOffset> Resolve(DateOnly date, TimeOnly time, TimeZoneInfo zone)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(time), DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
        {
            return [];
        }

        if (zone.IsAmbiguousTime(local))
        {
            return zone.GetAmbiguousTimeOffsets(local)
                .Select(offset => new DateTimeOffset(local, offset))
                .Distinct()
                .OrderBy(instant => instant)
                .ToArray();
        }

        return [new DateTimeOffset(local, zone.GetUtcOffset(local))];
    }
}

public static class SlotCalculator
{
    public static IReadOnlyList<SlotOffer> Calculate(
        DateOnly date,
        DateTimeOffset now,
        BusinessDay business,
        bool serviceActive,
        int durationMinutes,
        int bufferBeforeMinutes,
        int bufferAfterMinutes,
        IReadOnlyList<EmployeeDay> employees)
    {
        if (!business.AcceptsBookings || !serviceActive)
        {
            return [];
        }

        if (durationMinutes <= 0 || bufferBeforeMinutes < 0 || bufferAfterMinutes < 0 || business.SlotGridMinutes <= 0)
        {
            return [];
        }

        if (!LocalClock.TryGetZone(business.TimeZoneId, out var zone))
        {
            return [];
        }

        var dayStartInstants = LocalClock.Resolve(date, TimeOnly.MinValue, zone);
        var dayEndInstants = LocalClock.Resolve(date.AddDays(1), TimeOnly.MinValue, zone);
        if (dayStartInstants.Count == 0 || dayEndInstants.Count == 0)
        {
            return [];
        }

        var dayStart = dayStartInstants[0];
        var dayEnd = dayEndInstants[0];
        var found = new List<(DateTimeOffset Start, Guid EmployeeId, int Blocks)>();

        foreach (var employee in employees)
        {
            if (!employee.Active || !employee.Assigned || employee.Holidays.Contains(date))
            {
                continue;
            }

            // Stored blocks already include appointment buffers. Subtract them as opaque
            // busy time, and apply this service's buffer only while testing a candidate.
            var windows = OpenWindows(date, zone, business.OpeningHours, employee.WeeklyHours);
            windows = Subtract(windows, Ranges(date, zone, employee.Breaks));
            windows = Subtract(windows, employee.TimeOff);
            windows = Subtract(windows, employee.BlockedRanges);
            var blocksToday = employee.BlockedRanges.Count(range => range.Start < dayEnd && dayStart < range.End);

            for (var minute = 0; minute < 24 * 60; minute += business.SlotGridMinutes)
            {
                foreach (var start in LocalClock.Resolve(date, TimeOnly.FromTimeSpan(TimeSpan.FromMinutes(minute)), zone))
                {
                    var end = start.AddMinutes(durationMinutes);
                    var span = new TimeRange(start.AddMinutes(-bufferBeforeMinutes), end.AddMinutes(bufferAfterMinutes));
                    if (span.Start >= span.End || !Contains(windows, span))
                    {
                        continue;
                    }

                    if (start < now.AddMinutes(business.MinimumNoticeMinutes) || start > now.AddDays(business.MaximumAdvanceDays))
                    {
                        continue;
                    }

                    found.Add((start, employee.EmployeeId, blocksToday));
                }
            }
        }

        return found
            .GroupBy(item => item.Start)
            .OrderBy(group => group.Key)
            .Select(group =>
            {
                var ids = group
                    .OrderBy(item => item.Blocks)
                    .ThenBy(item => item.EmployeeId)
                    .Select(item => item.EmployeeId)
                    .Distinct()
                    .ToArray();
                var local = TimeZoneInfo.ConvertTime(group.Key, zone);
                return new SlotOffer(
                    group.Key,
                    group.Key.AddMinutes(durationMinutes),
                    local.ToString("HH:mm", CultureInfo.InvariantCulture),
                    durationMinutes,
                    ids);
            })
            .ToArray();
    }

    private static List<TimeRange> OpenWindows(
        DateOnly date,
        TimeZoneInfo zone,
        IReadOnlyList<LocalHours> businessHours,
        IReadOnlyList<LocalHours> employeeHours)
    {
        var business = Ranges(date, zone, businessHours.Where(item => item.Day == date.DayOfWeek));
        var employee = Ranges(date, zone, employeeHours.Where(item => item.Day == date.DayOfWeek));
        var windows = new List<TimeRange>();
        foreach (var left in business)
        {
            foreach (var right in employee)
            {
                var start = left.Start > right.Start ? left.Start : right.Start;
                var end = left.End < right.End ? left.End : right.End;
                if (start < end)
                {
                    windows.Add(new TimeRange(start, end));
                }
            }
        }

        return windows;
    }

    private static List<TimeRange> Ranges(DateOnly date, TimeZoneInfo zone, IEnumerable<LocalHours> hours)
    {
        var ranges = new List<TimeRange>();
        foreach (var item in hours)
        {
            var starts = LocalClock.Resolve(date, item.StartsAt, zone);
            var ends = LocalClock.Resolve(date, item.EndsAt, zone);
            if (starts.Count == 0 || ends.Count == 0)
            {
                continue;
            }

            var start = starts.Min();
            var end = ends.Max();
            if (start < end)
            {
                ranges.Add(new TimeRange(start, end));
            }
        }

        return ranges;
    }

    private static List<TimeRange> Subtract(List<TimeRange> windows, IEnumerable<TimeRange> cuts)
    {
        foreach (var cut in cuts)
        {
            if (cut.Start >= cut.End)
            {
                continue;
            }

            var next = new List<TimeRange>();
            foreach (var window in windows)
            {
                if (window.End <= cut.Start || cut.End <= window.Start)
                {
                    next.Add(window);
                    continue;
                }

                if (window.Start < cut.Start)
                {
                    next.Add(new TimeRange(window.Start, cut.Start));
                }

                if (cut.End < window.End)
                {
                    next.Add(new TimeRange(cut.End, window.End));
                }
            }

            windows = next;
        }

        return windows;
    }

    private static bool Contains(IReadOnlyList<TimeRange> windows, TimeRange span) =>
        windows.Any(window => window.Start <= span.Start && span.End <= window.End);
}
