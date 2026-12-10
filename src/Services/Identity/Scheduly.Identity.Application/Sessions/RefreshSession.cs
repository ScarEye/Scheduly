using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Application.Accounts;

namespace Scheduly.Identity.Application.Sessions;

public sealed class RefreshSession(IUserAccounts accounts, IRefreshTokenStore refreshTokens, SessionIssuer sessions, TimeProvider time)
{
    public async Task<Result<AuthSession>> ExecuteAsync(string refreshToken, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
        {
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid refresh token.");
        }

        var stored = await refreshTokens.FindByHashAsync(SecretTokens.Hash(refreshToken.Trim()), cancellationToken);
        if (stored is null || stored.ExpiresAt <= time.GetUtcNow())
        {
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid refresh token.");
        }

        if (stored.WasRevoked)
        {
            await refreshTokens.RevokeFamilyAsync(stored.FamilyId, time.GetUtcNow(), cancellationToken);
            await refreshTokens.SaveChangesAsync(cancellationToken);
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid refresh token.");
        }

        var account = await accounts.FindByIdAsync(stored.UserId, cancellationToken);
        if (account is not { EmailConfirmed: true })
        {
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid refresh token.");
        }

        stored.Revoke(time.GetUtcNow());
        return await sessions.IssueAsync(
            account.Id,
            account.Email,
            stored.MembershipId,
            stored.FamilyId,
            adoptSingleMembership: stored.MembershipId is null,
            cancellationToken);
    }
}
