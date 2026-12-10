using Scheduly.BuildingBlocks.Application;
using Scheduly.Availability.Domain;

namespace Scheduly.Availability.Application;

public sealed record AvailabilityQuery(
    Guid BusinessId,
    Guid ServiceId,
    DateOnly Date,
    Guid? EmployeeId,
    int? DurationMinutes);

public sealed record SlotView(
    DateTimeOffset Start,
    DateTimeOffset End,
    Guid EmployeeId,
    IReadOnlyList<Guid> EmployeeIds,
    string LocalStart,
    int DurationMinutes);

public sealed record AvailabilityView(
    DateOnly Date,
    string TimeZoneId,
    int DurationMinutes,
    IReadOnlyList<SlotView> Slots);

public sealed record EmployeeCalendar(
    Guid EmployeeId,
    bool Active,
    IReadOnlyList<LocalHours> WeeklyHours,
    IReadOnlyList<LocalHours> Breaks,
    IReadOnlyList<DateOnly> Holidays,
    IReadOnlyList<TimeRange> TimeOff);

public interface IBusinessSchedules
{
    Task<Result<BusinessDay>> GetAsync(Guid businessId, CancellationToken cancellationToken);
}

public interface IServiceCatalog
{
    Task<Result<ServiceDefinition>> GetAsync(Guid businessId, Guid serviceId, CancellationToken cancellationToken);
}

public interface IEmployeeCalendars
{
    Task<Result<EmployeeCalendar>> GetAsync(Guid businessId, Guid employeeId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}

public interface IBlockedRanges
{
    Task<Result<IReadOnlyList<TimeRange>>> GetAsync(Guid businessId, Guid employeeId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);
}
