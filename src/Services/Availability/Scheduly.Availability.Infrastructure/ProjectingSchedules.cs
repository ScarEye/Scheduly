using Scheduly.Availability.Application;
using Scheduly.Availability.Domain;
using Scheduly.Availability.Infrastructure.Persistence;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Availability.Infrastructure;

public sealed class ProjectingBusinessSchedules(ProjectionStore store, BusinessScheduleClient inner) : IBusinessSchedules
{
    public async Task<Result<BusinessDay>> GetAsync(Guid businessId, CancellationToken cancellationToken)
    {
        var projected = await store.TryBusinessAsync(businessId, cancellationToken);
        return projected is null ? await inner.GetAsync(businessId, cancellationToken) : Result<BusinessDay>.Success(projected);
    }
}

public sealed class ProjectingServiceCatalog(ProjectionStore store, ServiceCatalogClient inner) : IServiceCatalog
{
    public async Task<Result<ServiceDefinition>> GetAsync(Guid businessId, Guid serviceId, CancellationToken cancellationToken)
    {
        var projected = await store.TryServiceAsync(businessId, serviceId, cancellationToken);
        return projected is null ? await inner.GetAsync(businessId, serviceId, cancellationToken) : Result<ServiceDefinition>.Success(projected);
    }
}

public sealed class ProjectingEmployeeCalendars(ProjectionStore store, EmployeeCalendarClient inner) : IEmployeeCalendars
{
    public async Task<Result<EmployeeCalendar>> GetAsync(Guid businessId, Guid employeeId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var projected = await store.TryEmployeeAsync(businessId, employeeId, from, to, cancellationToken);
        return projected is null
            ? await inner.GetAsync(businessId, employeeId, from, to, cancellationToken)
            : Result<EmployeeCalendar>.Success(projected);
    }
}

public sealed class ProjectingBlockedRanges(ProjectionStore store, BlockedRangeClient inner) : IBlockedRanges
{
    public async Task<Result<IReadOnlyList<TimeRange>>> GetAsync(Guid businessId, Guid employeeId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var projected = await store.TryBlocksAsync(businessId, employeeId, from, to, cancellationToken);
        return projected is null
            ? await inner.GetAsync(businessId, employeeId, from, to, cancellationToken)
            : Result<IReadOnlyList<TimeRange>>.Success(projected);
    }
}
