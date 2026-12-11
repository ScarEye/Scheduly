using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Catalog.Application;
using Scheduly.Catalog.Domain;
using Scheduly.Contracts.V1;

namespace Scheduly.Catalog.Infrastructure.Persistence;

public sealed class CatalogChangeLog(SchedulyCatalogDbContext db) : ICatalogChangeLog
{
    public void ServiceChanged(ServiceOffering service, DateTimeOffset occurredAt)
    {
        OutboxWriter.Add(db, Snapshot(service, occurredAt), occurredAt);
    }

    public void AssignmentsChanged(ServiceOffering service, DateTimeOffset occurredAt)
    {
        OutboxWriter.Add(db, new ServiceAssignmentChanged(
            Guid.Empty,
            service.BusinessId,
            service.Id,
            service.Assignments.Select(assignment => assignment.EmployeeId).Distinct().Order().ToArray(),
            occurredAt), occurredAt);
    }

    internal static ServiceChanged Snapshot(ServiceOffering service, DateTimeOffset occurredAt) => new(
        Guid.Empty,
        service.BusinessId,
        service.Id,
        service.IsActive,
        service.DurationMode.ToString(),
        service.DurationMinutes,
        service.MinMinutes,
        service.MaxMinutes,
        service.StepMinutes,
        service.BufferBeforeMinutes,
        service.BufferAfterMinutes,
        service.Assignments.Select(assignment => assignment.EmployeeId).Distinct().Order().ToArray(),
        occurredAt);
}
