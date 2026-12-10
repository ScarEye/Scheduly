using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Domain;

namespace Scheduly.Identity.Application.Accounts;

public sealed class SessionIssuer(
    IMembershipStore memberships,
    IRefreshTokenStore refreshTokens,
    IAccessTokens accessTokens,
    TimeProvider time)
{
    public async Task<Result<AuthSession>> IssueAsync(
        Guid userId,
        string email,
        Guid? requestedMembershipId,
        Guid? familyId,
        bool adoptSingleMembership,
        CancellationToken cancellationToken)
    {
        var membership = await ResolveMembershipAsync(userId, requestedMembershipId, adoptSingleMembership, cancellationToken);
        var now = time.GetUtcNow();
        var raw = SecretTokens.NewRefreshToken();
        var refresh = RefreshToken.Issue(
            userId,
            familyId ?? Guid.NewGuid(),
            membership?.Id,
            SecretTokens.Hash(raw),
            now,
            now.Add(accessTokens.RefreshLifetime));

        await refreshTokens.AddAsync(refresh, cancellationToken);
        await refreshTokens.SaveChangesAsync(cancellationToken);

        var access = accessTokens.CreateUserToken(
            new UserTokenSubject(userId, email, RoleName(membership), membership?.BusinessId, membership?.Id),
            now);

        return Result<AuthSession>.Success(new AuthSession(access, raw, accessTokens.AccessTokenSeconds));
    }

    private async Task<Membership?> ResolveMembershipAsync(
        Guid userId,
        Guid? requestedMembershipId,
        bool adoptSingleMembership,
        CancellationToken cancellationToken)
    {
        if (requestedMembershipId is Guid membershipId)
        {
            var selected = await memberships.FindAsync(membershipId, cancellationToken);
            if (selected is null || selected.UserId != userId || selected.Status != MembershipStatus.Active)
            {
                return null;
            }

            return selected;
        }

        if (!adoptSingleMembership)
        {
            return null;
        }

        var active = await memberships.ListActiveForUserAsync(userId, cancellationToken);
        return active.Count == 1 ? active[0] : null;
    }

    private static string? RoleName(Membership? membership) => membership?.Role switch
    {
        MembershipRole.PlatformAdmin => AccountRoles.PlatformAdmin,
        MembershipRole.BusinessOwner => AccountRoles.BusinessOwner,
        MembershipRole.Employee => AccountRoles.Employee,
        _ => null,
    };
}
