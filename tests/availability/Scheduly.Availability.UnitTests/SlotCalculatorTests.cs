using Scheduly.Availability.Domain;

namespace Scheduly.Availability.UnitTests;

public sealed class SlotCalculatorTests
{
    private static readonly DateOnly Monday = new(2026, 6, 15);
    private static readonly DateTimeOffset Earlier = new(2026, 6, 1, 8, 0, 0, TimeSpan.Zero);
    private static readonly Guid Ada = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccccc");

    [Fact]
    public void SlotInsideHours_IsReturned()
    {
        var slots = Calculate(Monday, Earlier, Salon(), 30, 0, 0, [Staff()]);

        var first = Assert.Single(slots, slot => slot.LocalStart == "09:00");
        Assert.Equal(new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.FromHours(2)), first.Start);
        Assert.Equal(first.Start.AddMinutes(30), first.End);
        Assert.Equal(Ada, first.EmployeeIds[0]);
    }

    [Fact]
    public void SlotThatWouldRunPastClosing_IsExcluded()
    {
        var slots = Calculate(Monday, Earlier, Salon(grid: 30), 60, 0, 0, [Staff()]);

        Assert.Contains(slots, slot => slot.LocalStart == "16:00");
        Assert.DoesNotContain(slots, slot => slot.LocalStart == "16:30");
    }

    [Fact]
    public void BufferBefore_CollidesWithPreviousBlock()
    {
        var block = new TimeRange(
            new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.FromHours(2)),
            new DateTimeOffset(2026, 6, 15, 10, 0, 0, TimeSpan.FromHours(2)));
        var slots = Calculate(Monday, Earlier, Salon(), 30, 15, 0, [Staff(blocks: [block])]);

        Assert.DoesNotContain(slots, slot => slot.LocalStart == "10:00");
        Assert.Contains(slots, slot => slot.LocalStart == "10:15");
    }

    [Fact]
    public void Break_PunchesAHole()
    {
        var slots = Calculate(
            Monday,
            Earlier,
            Salon(),
            30,
            0,
            0,
            [Staff(breaks: [new LocalHours(DayOfWeek.Monday, new TimeOnly(12, 0), new TimeOnly(12, 30))])]);

        Assert.Contains(slots, slot => slot.LocalStart == "11:30");
        Assert.DoesNotContain(slots, slot => slot.LocalStart == "12:00");
        Assert.Contains(slots, slot => slot.LocalStart == "12:30");
    }

    [Fact]
    public void TimeOff_RemovesTheDay()
    {
        var timeOff = new TimeRange(
            new DateTimeOffset(2026, 6, 14, 22, 0, 0, TimeSpan.Zero),
            new DateTimeOffset(2026, 6, 15, 22, 0, 0, TimeSpan.Zero));
        var slots = Calculate(Monday, Earlier, Salon(), 30, 0, 0, [Staff(timeOff: [timeOff])]);

        Assert.Empty(slots);
    }

    [Fact]
    public void InactiveOrUnassignedEmployee_YieldsNothing()
    {
        Assert.Empty(Calculate(Monday, Earlier, Salon(), 30, 0, 0, [Staff(active: false)]));
        Assert.Empty(Calculate(Monday, Earlier, Salon(), 30, 0, 0, [Staff(assigned: false)]));
    }

    [Fact]
    public void MinimumNotice_RemovesTheSoonSlot()
    {
        var now = new DateTimeOffset(2026, 6, 15, 9, 0, 0, TimeSpan.FromHours(2));
        var slots = Calculate(Monday, now, Salon(notice: 60, grid: 30), 30, 0, 0, [Staff()]);

        Assert.DoesNotContain(slots, slot => slot.LocalStart == "09:00");
        Assert.DoesNotContain(slots, slot => slot.LocalStart == "09:30");
        Assert.Contains(slots, slot => slot.LocalStart == "10:00");
    }

    [Fact]
    public void FlexibleDuration_UsesRequestedLength()
    {
        var service = new ServiceDefinition(true, true, null, 45, 120, 15, 0, 0, [Ada]);
        var selected = DurationSelection.TrySelect(service, 90, out var duration, out var error);

        Assert.True(selected);
        Assert.Equal(string.Empty, error);
        Assert.Equal(90, duration);
        Assert.False(DurationSelection.TrySelect(service, 50, out _, out _));

        var slots = Calculate(Monday, Earlier, Salon(), duration, 0, 0, [Staff()]);
        var first = Assert.Single(slots, slot => slot.LocalStart == "09:00");
        Assert.Equal(first.Start.AddMinutes(90), first.End);
        Assert.Equal(90, first.DurationMinutes);
    }

    [Fact]
    public void CandidateOrder_IsDeterministic()
    {
        var quiet = Guid.Parse("00000000-0000-0000-0000-000000000002");
        var busy = Guid.Parse("00000000-0000-0000-0000-000000000001");
        var block = new TimeRange(
            new DateTimeOffset(2026, 6, 15, 15, 0, 0, TimeSpan.FromHours(2)),
            new DateTimeOffset(2026, 6, 15, 16, 0, 0, TimeSpan.FromHours(2)));
        var slots = Calculate(
            Monday,
            Earlier,
            Salon(),
            30,
            0,
            0,
            [Staff(busy, blocks: [block]), Staff(quiet)]);

        var nine = Assert.Single(slots, slot => slot.LocalStart == "09:00");
        Assert.Equal([quiet, busy], nine.EmployeeIds);

        var tied = Calculate(Monday, Earlier, Salon(), 30, 0, 0, [Staff(quiet), Staff(busy)]);
        Assert.Equal([busy, quiet], Assert.Single(tied, slot => slot.LocalStart == "09:00").EmployeeIds);
    }

    [Fact]
    public void SpringForward_ProducesNoSlotInTheMissingHour()
    {
        var date = new DateOnly(2026, 3, 29);
        Assert.Equal(DayOfWeek.Sunday, date.DayOfWeek);
        var slots = Calculate(
            date,
            new DateTimeOffset(2026, 3, 1, 8, 0, 0, TimeSpan.Zero),
            Day(DayOfWeek.Sunday, new TimeOnly(1, 0), new TimeOnly(4, 0), grid: 30),
            30,
            0,
            0,
            [Staff(hours: new LocalHours(DayOfWeek.Sunday, new TimeOnly(1, 0), new TimeOnly(4, 0)))]);

        Assert.Contains(slots, slot => slot.LocalStart == "01:30");
        Assert.Contains(slots, slot => slot.LocalStart == "03:00");
        Assert.DoesNotContain(slots, slot => slot.LocalStart.StartsWith("02:", StringComparison.Ordinal));
    }

    [Fact]
    public void FallBack_DoesNotEmitTwoSlotsWithTheSameOffset()
    {
        var date = new DateOnly(2026, 10, 25);
        Assert.Equal(DayOfWeek.Sunday, date.DayOfWeek);
        var slots = Calculate(
            date,
            new DateTimeOffset(2026, 10, 1, 8, 0, 0, TimeSpan.Zero),
            Day(DayOfWeek.Sunday, new TimeOnly(1, 0), new TimeOnly(4, 0), grid: 30),
            30,
            0,
            0,
            [Staff(hours: new LocalHours(DayOfWeek.Sunday, new TimeOnly(1, 0), new TimeOnly(4, 0)))]);

        Assert.Equal(slots.Count, slots.Select(slot => slot.Start).Distinct().Count());
        var two = slots.Where(slot => slot.LocalStart == "02:00").ToArray();
        Assert.Equal(2, two.Length);
        Assert.NotEqual(two[0].Start, two[1].Start);
    }

    private static BusinessDay Salon(int notice = 60, int grid = 15) =>
        Day(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 0), notice, grid);

    private static BusinessDay Day(DayOfWeek day, TimeOnly open, TimeOnly close, int notice = 60, int grid = 15) =>
        new("Europe/Warsaw", true, notice, 60, grid, [new LocalHours(day, open, close)]);

    private static EmployeeDay Staff(
        Guid? id = null,
        bool active = true,
        bool assigned = true,
        LocalHours? hours = null,
        IReadOnlyList<LocalHours>? breaks = null,
        IReadOnlyList<TimeRange>? timeOff = null,
        IReadOnlyList<TimeRange>? blocks = null) =>
        new(
            id ?? Ada,
            active,
            assigned,
            [hours ?? new LocalHours(DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 0))],
            breaks ?? [],
            [],
            timeOff ?? [],
            blocks ?? []);

    private static IReadOnlyList<SlotOffer> Calculate(
        DateOnly date,
        DateTimeOffset now,
        BusinessDay business,
        int duration,
        int bufferBefore,
        int bufferAfter,
        IReadOnlyList<EmployeeDay> employees) =>
        SlotCalculator.Calculate(date, now, business, true, duration, bufferBefore, bufferAfter, employees);
}
