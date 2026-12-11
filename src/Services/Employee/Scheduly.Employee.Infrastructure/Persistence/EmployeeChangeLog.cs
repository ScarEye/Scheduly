using System.Globalization;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Contracts.V1;
using Scheduly.Employee.Application;
using Scheduly.Employee.Domain;

namespace Scheduly.Employee.Infrastructure.Persistence;

public sealed class EmployeeChangeLog(SchedulyEmployeeDbContext db) : IEmployeeChangeLog
{
    public void ScheduleChanged(EmployeeProfile employee, DateTimeOffset occurredAt)
    {
        OutboxWriter.Add(db, new WorkingHoursChanged(
            Guid.Empty,
            employee.BusinessId,
            employee.Id,
            employee.IsActive,
            Intervals(employee.Hours.Select(hours => (hours.Day, hours.StartsAt, hours.EndsAt))),
            Intervals(employee.Breaks.Select(period => (period.Day, period.StartsAt, period.EndsAt))),
            Holidays(employee),
            Absences(employee),
            occurredAt), occurredAt);
    }

    public void TimeOffChanged(EmployeeProfile employee, DateTimeOffset occurredAt)
    {
        OutboxWriter.Add(db, new Scheduly.Contracts.V1.TimeOffChanged(
            Guid.Empty,
            employee.BusinessId,
            employee.Id,
            employee.IsActive,
            Intervals(employee.Hours.Select(hours => (hours.Day, hours.StartsAt, hours.EndsAt))),
            Intervals(employee.Breaks.Select(period => (period.Day, period.StartsAt, period.EndsAt))),
            Holidays(employee),
            Absences(employee),
            occurredAt), occurredAt);
    }

    public void Deactivated(EmployeeProfile employee, DateTimeOffset occurredAt)
    {
        OutboxWriter.Add(db, new EmployeeDeactivated(Guid.Empty, employee.BusinessId, employee.Id, occurredAt), occurredAt);
    }

    private static LocalIntervalDto[] Intervals(IEnumerable<(DayOfWeek Day, TimeOnly StartsAt, TimeOnly EndsAt)> items) =>
        items
            .OrderBy(item => item.Day)
            .ThenBy(item => item.StartsAt)
            .Select(item => new LocalIntervalDto(item.Day.ToString(), Clock(item.StartsAt), Clock(item.EndsAt)))
            .ToArray();

    private static string[] Holidays(EmployeeProfile employee) =>
        employee.Holidays.OrderBy(holiday => holiday.Date).Select(holiday => holiday.Date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)).ToArray();

    private static TimeOffDto[] Absences(EmployeeProfile employee) =>
        employee.TimeOff.OrderBy(item => item.StartsAt).Select(item => new TimeOffDto(item.StartsAt, item.EndsAt)).ToArray();

    private static string Clock(TimeOnly time) => time.ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}
