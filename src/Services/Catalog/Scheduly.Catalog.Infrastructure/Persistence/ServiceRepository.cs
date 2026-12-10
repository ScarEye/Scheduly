using Microsoft.EntityFrameworkCore;
using Scheduly.Catalog.Application;
using Scheduly.Catalog.Domain;

namespace Scheduly.Catalog.Infrastructure.Persistence;

public sealed class ServiceRepository(SchedulyCatalogDbContext db) : IServiceRepository
{
    public Task AddAsync(ServiceOffering service, CancellationToken cancellationToken)
    {
        db.Services.Add(service);
        return Task.CompletedTask;
    }

    public Task<ServiceOffering?> FindAsync(Guid serviceId, CancellationToken cancellationToken)
    {
        return db.Services.Include(service => service.Assignments).FirstOrDefaultAsync(service => service.Id == serviceId, cancellationToken);
    }

    public async Task<IReadOnlyList<ServiceOffering>> ListAsync(CancellationToken cancellationToken)
    {
        return await db.Services.Include(service => service.Assignments).OrderBy(service => service.Name).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ServiceOffering>> ListAssignedToAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        return await db.Services
            .Include(service => service.Assignments)
            .Where(service => service.Assignments.Any(assignment => assignment.EmployeeId == employeeId))
            .ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
