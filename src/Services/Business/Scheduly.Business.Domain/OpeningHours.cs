namespace Scheduly.Business.Domain;

public sealed class OpeningHours
{
    private OpeningHours()
    {
    }

    public Guid Id { get; private set; }

    public Guid BusinessId { get; private set; }

    public DayOfWeek Day { get; private set; }

    public TimeOnly OpensAt { get; private set; }

    public TimeOnly ClosesAt { get; private set; }

    public static bool TryCreate(Guid businessId, DayOfWeek day, TimeOnly opensAt, TimeOnly closesAt, out OpeningHours? hours, out string error)
    {
        hours = null;
        if (businessId == Guid.Empty)
        {
            error = "Business is required.";
            return false;
        }

        if (opensAt >= closesAt)
        {
            error = "Opening time must be before closing time on the same local day.";
            return false;
        }

        hours = new OpeningHours
        {
            Id = Guid.NewGuid(),
            BusinessId = businessId,
            Day = day,
            OpensAt = opensAt,
            ClosesAt = closesAt,
        };
        error = string.Empty;
        return true;
    }

    public static bool TryCreateSet(
        Guid businessId,
        IReadOnlyList<(DayOfWeek Day, TimeOnly OpensAt, TimeOnly ClosesAt)> items,
        out List<OpeningHours> hours,
        out string error)
    {
        hours = [];
        var seen = new HashSet<DayOfWeek>();
        foreach (var item in items)
        {
            if (!seen.Add(item.Day))
            {
                error = "Each day can have one opening range.";
                hours = [];
                return false;
            }

            if (!TryCreate(businessId, item.Day, item.OpensAt, item.ClosesAt, out var row, out error))
            {
                hours = [];
                return false;
            }

            hours.Add(row!);
        }

        error = string.Empty;
        return true;
    }
}
