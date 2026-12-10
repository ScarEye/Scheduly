using Scheduly.Employee.Domain;

namespace Scheduly.Employee.UnitTests;

public sealed class ScheduleRulesTests
{
    [Fact]
    public void WeeklyHours_RejectCloseBeforeOpen()
    {
        var created = LocalIntervalRules.TryCreate(
            DayOfWeek.Monday,
            new TimeOnly(17, 0),
            new TimeOnly(9, 0),
            out _,
            out var error);

        Assert.False(created);
        Assert.Contains("before", error, StringComparison.OrdinalIgnoreCase);
    }
}
