using Microsoft.EntityFrameworkCore;
using Scheduly.BuildingBlocks.Messaging;
using Scheduly.Catalog.Infrastructure.Persistence;
using Scheduly.Contracts.V1;

namespace Scheduly.Catalog.Infrastructure.Messaging;

/// <summary>
/// Drops assignments when an employee is deactivated. The owner call saves the deactivation first, then removes assignments over HTTP.
/// This event covers an assignment that lands in the same moment, and a catalog call that fails after the outbox row is stored. Appointment rechecks that the employee is active before a booking commits.
/// </summary>
public sealed class EmployeeDeactivatedHandler(SchedulyCatalogDbContext db, TimeProvider time) : IIntegrationHandler
{
    public async Task HandleAsync(IntegrationEventEnvelope envelope, CancellationToken cancellationToken)
    {
        if (!string.Equals(envelope.Type, EventNames.EmployeeDeactivated, StringComparison.Ordinal))
        {
            return;
        }

        var payload = EventJson.ReadPayload<EmployeeDeactivated>(envelope);
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        db.Set<InboxMessage>().Add(new InboxMessage
        {
            EventId = envelope.EventId,
            Type = envelope.Type,
            ProcessedAt = time.GetUtcNow(),
        });

        var assigned = await db.Assignments.IgnoreQueryFilters()
            .Where(assignment => assignment.BusinessId == payload.BusinessId && assignment.EmployeeId == payload.EmployeeId)
            .ToListAsync(cancellationToken);
        var serviceIds = assigned.Select(assignment => assignment.ServiceId).Distinct().ToArray();
        db.Assignments.RemoveRange(assigned);
        foreach (var serviceId in serviceIds)
        {
            var remaining = await db.Assignments.IgnoreQueryFilters()
                .Where(assignment => assignment.ServiceId == serviceId && assignment.EmployeeId != payload.EmployeeId)
                .Select(assignment => assignment.EmployeeId)
                .ToListAsync(cancellationToken);
            OutboxWriter.Add(
                db,
                new ServiceAssignmentChanged(Guid.Empty, payload.BusinessId, serviceId, remaining, payload.OccurredAt),
                payload.OccurredAt);
        }

        try
        {
            await db.SaveChangesAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
        catch (DbUpdateException exception) when (PostgresErrors.IsUnique(exception))
        {
            db.ChangeTracker.Clear();
            await transaction.RollbackAsync(cancellationToken);
        }
    }
}
