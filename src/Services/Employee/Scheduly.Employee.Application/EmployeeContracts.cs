using Scheduly.BuildingBlocks.Application;
using Scheduly.Employee.Domain;

namespace Scheduly.Employee.Application;

public sealed record IntervalInput(DayOfWeek Day, TimeOnly StartsAt, TimeOnly EndsAt);

public sealed record HolidayInput(DateOnly Date, string? Name);

public sealed record InviteEmployeeCommand(string Email, string Name, bool BookOnBehalf, bool ManageOwnSchedule);

public sealed record UpdateEmployeeCommand(string Name, bool BookOnBehalf, bool ManageOwnSchedule);

public sealed record ReplaceScheduleCommand(
    IReadOnlyList<IntervalInput> Hours,
    IReadOnlyList<IntervalInput> Breaks,
    IReadOnlyList<HolidayInput> Holidays);

public sealed record AddTimeOffCommand(DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Note);

public sealed record IntervalResponse(string Day, string StartsAt, string EndsAt);

public sealed record HolidayResponse(DateOnly Date, string? Name);

public sealed record TimeOffResponse(Guid Id, DateTimeOffset StartsAt, DateTimeOffset EndsAt, string? Note);

public sealed record EmployeeResponse(
    Guid Id,
    Guid BusinessId,
    Guid? IdentityUserId,
    string Name,
    string Email,
    string Status,
    bool Active,
    bool BookOnBehalf,
    bool ManageOwnSchedule,
    IReadOnlyList<IntervalResponse> Hours,
    IReadOnlyList<IntervalResponse> Breaks,
    IReadOnlyList<HolidayResponse> Holidays,
    IReadOnlyList<TimeOffResponse> TimeOff);

public sealed record EmployeeSummaryResponse(Guid Id, string Name, bool Active, Guid? IdentityUserId);

public sealed record CalendarResponse(
    Guid EmployeeId,
    Guid BusinessId,
    bool Active,
    IReadOnlyList<IntervalResponse> WeeklyHours,
    IReadOnlyList<IntervalResponse> Breaks,
    IReadOnlyList<HolidayResponse> Holidays,
    IReadOnlyList<TimeOffResponse> TimeOff);

public interface IEmployeeRepository
{
    Task AddAsync(EmployeeProfile employee, CancellationToken cancellationToken);

    void Remove(EmployeeProfile employee);

    Task<EmployeeProfile?> FindAsync(Guid employeeId, CancellationToken cancellationToken);

    Task<EmployeeProfile?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    Task<EmployeeProfile?> FindByIdentityAsync(Guid identityUserId, CancellationToken cancellationToken);

    Task<IReadOnlyList<EmployeeProfile>> ListAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IIdentityInvitations
{
    Task<Result<Guid>> InviteAsync(string email, string name, Guid businessId, CancellationToken cancellationToken);
}

public interface ICatalogAssignments
{
    Task<Result> RemoveEmployeeAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken);
}

public static class EmployeeMapper
{
    public static EmployeeResponse ToResponse(EmployeeProfile employee) => new(
        employee.Id,
        employee.BusinessId,
        employee.IdentityUserId,
        employee.Name,
        employee.Email,
        employee.Status.ToString(),
        employee.IsActive,
        employee.BookOnBehalf,
        employee.ManageOwnSchedule,
        employee.Hours.Select(ToInterval).ToArray(),
        employee.Breaks.Select(ToInterval).ToArray(),
        employee.Holidays.Select(holiday => new HolidayResponse(holiday.Date, holiday.Name)).ToArray(),
        employee.TimeOff.Select(item => new TimeOffResponse(item.Id, item.StartsAt, item.EndsAt, item.Note)).ToArray());

    public static CalendarResponse ToCalendar(EmployeeProfile employee, DateTimeOffset from, DateTimeOffset to)
    {
        var timeOff = employee.TimeOff
            .Where(item => item.StartsAt < to && from < item.EndsAt)
            .Select(item => new TimeOffResponse(item.Id, item.StartsAt, item.EndsAt, item.Note))
            .ToArray();
        return new CalendarResponse(
            employee.Id,
            employee.BusinessId,
            employee.IsActive,
            employee.Hours.Select(ToInterval).ToArray(),
            employee.Breaks.Select(ToInterval).ToArray(),
            employee.Holidays.Select(holiday => new HolidayResponse(holiday.Date, holiday.Name)).ToArray(),
            timeOff);
    }

    private static IntervalResponse ToInterval(WeeklyHours hours) => new(hours.Day.ToString(), Format(hours.StartsAt), Format(hours.EndsAt));

    private static IntervalResponse ToInterval(BreakPeriod period) => new(period.Day.ToString(), Format(period.StartsAt), Format(period.EndsAt));

    private static string Format(TimeOnly time) => time.ToString("HH:mm:ss", System.Globalization.CultureInfo.InvariantCulture);
}
