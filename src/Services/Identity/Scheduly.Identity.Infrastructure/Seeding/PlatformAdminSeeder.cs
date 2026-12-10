using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Scheduly.Identity.Domain;
using Scheduly.Identity.Infrastructure.Persistence;

namespace Scheduly.Identity.Infrastructure.Seeding;

public sealed class PlatformAdminSeeder(
    IConfiguration configuration,
    UserManager<ApplicationUser> users,
    SchedulyIdentityDbContext db)
{
    public async Task SeedAsync(CancellationToken cancellationToken)
    {
        var email = configuration["PlatformAdmin:Email"];
        var password = configuration["PlatformAdmin:Password"];
        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrWhiteSpace(password))
        {
            return;
        }

        var user = await users.FindByEmailAsync(email);
        if (user is null)
        {
            user = new ApplicationUser
            {
                Id = Guid.NewGuid(),
                UserName = email,
                Email = email,
                EmailConfirmed = true,
            };

            var created = await users.CreateAsync(user, password);
            if (!created.Succeeded)
            {
                throw new InvalidOperationException("Platform admin seed failed.");
            }
        }
        else if (!user.EmailConfirmed)
        {
            user.EmailConfirmed = true;
            await users.UpdateAsync(user);
        }

        var existing = await db.Memberships.AnyAsync(
            membership => membership.UserId == user.Id && membership.Role == MembershipRole.PlatformAdmin,
            cancellationToken);
        if (existing)
        {
            return;
        }

        db.Memberships.Add(Membership.Create(user.Id, null, MembershipRole.PlatformAdmin));
        await db.SaveChangesAsync(cancellationToken);
    }
}
