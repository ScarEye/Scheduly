using Scheduly.Employee.Domain;

namespace Scheduly.Employee.Application;

public interface IEmployeeChangeLog
{
    void ScheduleChanged(EmployeeProfile employee, DateTimeOffset occurredAt);

    void TimeOffChanged(EmployeeProfile employee, DateTimeOffset occurredAt);

    void Deactivated(EmployeeProfile employee, DateTimeOffset occurredAt);
}
