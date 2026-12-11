using Microsoft.EntityFrameworkCore;
using Scheduly.Business.Application;
using Scheduly.Business.Domain;

namespace Scheduly.Business.Infrastructure.Persistence;

public sealed class BusinessRepository(SchedulyBusinessDbContext db) : IBusinessRepository
{
    public Task AddAsync(BusinessProfile business, CancellationToken cancellationToken)
    {
        db.Businesses.Add(business);
        return Task.CompletedTask;
    }

    public void Remove(BusinessProfile business) => db.Businesses.Remove(business);

    public Task<BusinessProfile?> FindCurrentAsync(CancellationToken cancellationToken)
    {
        return db.Businesses.Include(profile => profile.Hours).FirstOrDefaultAsync(cancellationToken);
    }

    public Task<BusinessProfile?> FindByIdAsync(Guid businessId, CancellationToken cancellationToken)
    {
        return db.Businesses.IgnoreQueryFilters().FirstOrDefaultAsync(profile => profile.Id == businessId, cancellationToken);
    }

    public Task<BusinessProfile?> FindBySlugAsync(string slug, CancellationToken cancellationToken)
    {
        return db.Businesses.IgnoreQueryFilters().FirstOrDefaultAsync(profile => profile.Slug == slug, cancellationToken);
    }

    public Task<bool> SlugExistsAsync(string slug, Guid? excludingBusinessId, CancellationToken cancellationToken)
    {
        return db.Businesses.IgnoreQueryFilters().AnyAsync(
            profile => profile.Slug == slug && (excludingBusinessId == null || profile.Id != excludingBusinessId),
            cancellationToken);
    }

    public Task<bool> OwnerHasBusinessAsync(Guid ownerUserId, CancellationToken cancellationToken)
    {
        return db.Businesses.IgnoreQueryFilters().AnyAsync(profile => profile.OwnerUserId == ownerUserId, cancellationToken);
    }

    public async Task<IReadOnlyList<BusinessProfile>> ListAllAsync(CancellationToken cancellationToken)
    {
        return await db.Businesses.IgnoreQueryFilters().OrderBy(profile => profile.Name).ToListAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);

    public async Task InTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(cancellationToken);
        await work(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }
}
