using Microsoft.EntityFrameworkCore;
using Scheduly.Employee.Application;
using Scheduly.Employee.Domain;

namespace Scheduly.Employee.Infrastructure.Persistence;

public sealed class EmployeeRepository(SchedulyEmployeeDbContext db) : IEmployeeRepository
{
    public Task AddAsync(EmployeeProfile employee, CancellationToken cancellationToken)
    {
        db.Employees.Add(employee);
        return Task.CompletedTask;
    }

    public void Remove(EmployeeProfile employee) => db.Employees.Remove(employee);

    public Task<EmployeeProfile?> FindAsync(Guid employeeId, CancellationToken cancellationToken)
    {
        return Query().FirstOrDefaultAsync(employee => employee.Id == employeeId, cancellationToken);
    }

    public Task<EmployeeProfile?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        return db.Employees.FirstOrDefaultAsync(employee => employee.Email == email, cancellationToken);
    }

    public Task<EmployeeProfile?> FindByIdentityAsync(Guid identityUserId, CancellationToken cancellationToken)
    {
        return Query().FirstOrDefaultAsync(employee => employee.IdentityUserId == identityUserId, cancellationToken);
    }

    public async Task<IReadOnlyList<EmployeeProfile>> ListAsync(CancellationToken cancellationToken)
    {
        return await Query().OrderBy(employee => employee.Name).ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    private IQueryable<EmployeeProfile> Query()
    {
        return db.Employees
            .Include(employee => employee.Hours)
            .Include(employee => employee.Breaks)
            .Include(employee => employee.Holidays)
            .Include(employee => employee.TimeOff);
    }
}
