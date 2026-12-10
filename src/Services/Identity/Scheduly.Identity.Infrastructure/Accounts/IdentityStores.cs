using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Domain;
using Scheduly.Identity.Infrastructure.Persistence;

namespace Scheduly.Identity.Infrastructure.Accounts;

public sealed class UserAccountStore(UserManager<ApplicationUser> users) : IUserAccounts
{
    public async Task<UserAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken)
    {
        var user = await users.FindByEmailAsync(email);
        return user is null ? null : Map(user);
    }

    public async Task<UserAccount?> FindByIdAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? null : Map(user);
    }

    public async Task<CreateAccountResult> CreateAsync(string email, string password, CancellationToken cancellationToken)
    {
        var user = new ApplicationUser
        {
            Id = Guid.NewGuid(),
            UserName = email,
            Email = email,
        };

        var result = await users.CreateAsync(user, password);
        if (result.Succeeded)
        {
            return new CreateAccountResult(CreateAccountStatus.Created, Map(user));
        }

        if (result.Errors.Any(error => error.Code is "DuplicateEmail" or "DuplicateUserName"))
        {
            return new CreateAccountResult(CreateAccountStatus.Duplicate, null);
        }

        return new CreateAccountResult(CreateAccountStatus.Invalid, null);
    }

    public async Task DeleteAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is not null)
        {
            await users.DeleteAsync(user);
        }
    }

    public async Task<string?> CreateEmailConfirmationTokenAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? null : await users.GenerateEmailConfirmationTokenAsync(user);
    }

    public async Task<bool> ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        var result = await users.ConfirmEmailAsync(user, token);
        if (result.Succeeded)
        {
            await users.UpdateSecurityStampAsync(user);
        }

        return result.Succeeded;
    }

    public async Task<bool> CheckPasswordAsync(Guid userId, string password, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null || await users.IsLockedOutAsync(user))
        {
            return false;
        }

        return await users.CheckPasswordAsync(user, password);
    }

    public async Task<string?> CreatePasswordResetTokenAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        return user is null ? null : await users.GeneratePasswordResetTokenAsync(user);
    }

    public async Task<bool> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        var result = await users.ResetPasswordAsync(user, token, newPassword);
        return result.Succeeded;
    }

    public async Task<bool> SetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        var token = await users.GeneratePasswordResetTokenAsync(user);
        var result = await users.ResetPasswordAsync(user, token, newPassword);
        return result.Succeeded;
    }

    public async Task<bool> ConfirmEmailDirectAsync(Guid userId, CancellationToken cancellationToken)
    {
        var user = await users.FindByIdAsync(userId.ToString());
        if (user is null)
        {
            return false;
        }

        if (user.EmailConfirmed)
        {
            return true;
        }

        var token = await users.GenerateEmailConfirmationTokenAsync(user);
        var result = await users.ConfirmEmailAsync(user, token);
        if (result.Succeeded)
        {
            await users.UpdateSecurityStampAsync(user);
        }

        return result.Succeeded;
    }

    private static UserAccount Map(ApplicationUser user) => new(user.Id, user.Email ?? string.Empty, user.EmailConfirmed);
}

public sealed class MembershipStore(SchedulyIdentityDbContext db) : IMembershipStore
{
    public Task<Membership?> FindAsync(Guid membershipId, CancellationToken cancellationToken)
    {
        return db.Memberships.FirstOrDefaultAsync(membership => membership.Id == membershipId, cancellationToken);
    }

    public Task<Membership?> FindOwnerAsync(Guid userId, Guid businessId, CancellationToken cancellationToken)
    {
        return db.Memberships.FirstOrDefaultAsync(
            membership => membership.UserId == userId
                && membership.BusinessId == businessId
                && membership.Role == MembershipRole.BusinessOwner,
            cancellationToken);
    }

    public Task<Membership?> FindTenantAsync(Guid userId, Guid businessId, CancellationToken cancellationToken)
    {
        return db.Memberships.FirstOrDefaultAsync(
            membership => membership.UserId == userId && membership.BusinessId == businessId,
            cancellationToken);
    }

    public async Task<IReadOnlyList<Membership>> ListActiveForUserAsync(Guid userId, CancellationToken cancellationToken)
    {
        return await db.Memberships
            .Where(membership => membership.UserId == userId && membership.Status == MembershipStatus.Active)
            .ToListAsync(cancellationToken);
    }

    public async Task AddAsync(Membership membership, CancellationToken cancellationToken)
    {
        db.Memberships.Add(membership);
        await db.SaveChangesAsync(cancellationToken);
    }
}

public sealed class RefreshTokenStore(SchedulyIdentityDbContext db) : IRefreshTokenStore
{
    public Task AddAsync(RefreshToken token, CancellationToken cancellationToken)
    {
        db.RefreshTokens.Add(token);
        return Task.CompletedTask;
    }

    public Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken)
    {
        return db.RefreshTokens.FirstOrDefaultAsync(token => token.TokenHash == tokenHash, cancellationToken);
    }

    public async Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tokens = await db.RefreshTokens.Where(token => token.FamilyId == familyId).ToListAsync(cancellationToken);
        foreach (var token in tokens)
        {
            token.Revoke(now);
        }
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}

public sealed class InvitationStore(SchedulyIdentityDbContext db) : Scheduly.Identity.Application.Invitations.IInvitationStore
{
    public async Task AddAsync(EmployeeInvitation invitation, CancellationToken cancellationToken)
    {
        db.EmployeeInvitations.Add(invitation);
        await db.SaveChangesAsync(cancellationToken);
    }

    public Task<EmployeeInvitation?> FindOpenByHashAsync(string email, string tokenHash, CancellationToken cancellationToken)
    {
        return db.EmployeeInvitations.FirstOrDefaultAsync(
            invitation => invitation.Email == email && invitation.TokenHash == tokenHash && invitation.ConsumedAt == null,
            cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
