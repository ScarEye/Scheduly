namespace Scheduly.Employee.Domain;

public enum EmployeeStatus
{
    Invited = 1,
    Active = 2,
    Deactivated = 3,
}

public sealed class EmployeeProfile
{
    private readonly List<WeeklyHours> _hours = [];
    private readonly List<BreakPeriod> _breaks = [];
    private readonly List<Holiday> _holidays = [];
    private readonly List<TimeOffEntry> _timeOff = [];

    private EmployeeProfile()
    {
    }

    public Guid Id { get; private set; }

    public Guid BusinessId { get; private set; }

    public Guid? IdentityUserId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public string Email { get; private set; } = string.Empty;

    public EmployeeStatus Status { get; private set; }

    public bool IsActive { get; private set; }

    public bool BookOnBehalf { get; private set; }

    public bool ManageOwnSchedule { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public IReadOnlyList<WeeklyHours> Hours => _hours;

    public IReadOnlyList<BreakPeriod> Breaks => _breaks;

    public IReadOnlyList<Holiday> Holidays => _holidays;

    public IReadOnlyList<TimeOffEntry> TimeOff => _timeOff;

    public static bool TryInvite(
        Guid businessId,
        string name,
        string email,
        bool bookOnBehalf,
        bool manageOwnSchedule,
        DateTimeOffset createdAt,
        out EmployeeProfile? employee,
        out string error)
    {
        employee = null;
        if (businessId == Guid.Empty)
        {
            error = "Business is required.";
            return false;
        }

        var cleanedName = name.Trim();
        if (cleanedName.Length is 0 or > 120)
        {
            error = "Name must be between 1 and 120 characters.";
            return false;
        }

        var cleanedEmail = email.Trim().ToLowerInvariant();
        if (cleanedEmail.Length is 0 or > 256 || !cleanedEmail.Contains('@'))
        {
            error = "A valid email is required.";
            return false;
        }

        employee = new EmployeeProfile
        {
            Id = Guid.NewGuid(),
            BusinessId = businessId,
            Name = cleanedName,
            Email = cleanedEmail,
            Status = EmployeeStatus.Invited,
            IsActive = false,
            BookOnBehalf = bookOnBehalf,
            ManageOwnSchedule = manageOwnSchedule,
            CreatedAt = createdAt,
        };
        error = string.Empty;
        return true;
    }

    public void AttachIdentity(Guid identityUserId)
    {
        if (identityUserId == Guid.Empty)
        {
            throw new ArgumentException("Identity user is required.", nameof(identityUserId));
        }

        IdentityUserId = identityUserId;
    }

    public bool TryActivate(out string error)
    {
        if (Status == EmployeeStatus.Deactivated)
        {
            error = "A deactivated employee cannot accept an invitation.";
            return false;
        }

        Status = EmployeeStatus.Active;
        IsActive = true;
        error = string.Empty;
        return true;
    }

    public void ChangePermissions(string name, bool bookOnBehalf, bool manageOwnSchedule)
    {
        var cleaned = name.Trim();
        if (cleaned.Length is 0 or > 120)
        {
            throw new ArgumentException("Name must be between 1 and 120 characters.", nameof(name));
        }

        Name = cleaned;
        BookOnBehalf = bookOnBehalf;
        ManageOwnSchedule = manageOwnSchedule;
    }

    public bool TryReplaceSchedule(
        IReadOnlyList<(DayOfWeek Day, TimeOnly StartsAt, TimeOnly EndsAt)> hours,
        IReadOnlyList<(DayOfWeek Day, TimeOnly StartsAt, TimeOnly EndsAt)> breaks,
        IReadOnlyList<(DateOnly Date, string? Name)> holidays,
        out string error)
    {
        if (!LocalIntervalRules.TryCreateHours(hours, out var hourIntervals, out error)
            || !LocalIntervalRules.TryCreateBreaks(breaks, out var breakIntervals, out error)
            || !Holiday.TryCreateSet(Id, BusinessId, holidays, out var holidayRows, out error))
        {
            return false;
        }

        _hours.Clear();
        _hours.AddRange(hourIntervals.Select(interval => WeeklyHours.From(Id, BusinessId, interval)));
        _breaks.Clear();
        _breaks.AddRange(breakIntervals.Select(interval => BreakPeriod.From(Id, BusinessId, interval)));
        _holidays.Clear();
        _holidays.AddRange(holidayRows);
        return true;
    }

    public bool TryAddTimeOff(DateTimeOffset startsAt, DateTimeOffset endsAt, string? note, out TimeOffEntry? timeOff, out string error)
    {
        if (!TimeOffEntry.TryCreate(Id, BusinessId, startsAt, endsAt, note, _timeOff, out timeOff, out error) || timeOff is null)
        {
            return false;
        }

        _timeOff.Add(timeOff);
        return true;
    }

    public bool RemoveTimeOff(Guid timeOffId)
    {
        var existing = _timeOff.FirstOrDefault(item => item.Id == timeOffId);
        if (existing is null)
        {
            return false;
        }

        _timeOff.Remove(existing);
        return true;
    }

    public void Deactivate()
    {
        Status = EmployeeStatus.Deactivated;
        IsActive = false;
    }
}
