using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Scheduly.Identity.Infrastructure.Persistence;

public sealed class SchedulyIdentityDbContextFactory : IDesignTimeDbContextFactory<SchedulyIdentityDbContext>
{
    public SchedulyIdentityDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<SchedulyIdentityDbContext>()
            .UseNpgsql("Host=localhost;Port=5432;Database=scheduly_identity;Username=scheduly;Password=scheduly_dev_password")
            .Options;
        return new SchedulyIdentityDbContext(options);
    }
}
