using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Domain;

namespace Scheduly.Identity.Application.Sessions;

public sealed record SwitchMembershipCommand(Guid UserId, string RefreshToken, Guid? MembershipId);

public sealed class SwitchMembership(
    IUserAccounts accounts,
    IMembershipStore memberships,
    IRefreshTokenStore refreshTokens,
    SessionIssuer sessions,
    TimeProvider time)
{
    public async Task<Result<AuthSession>> ExecuteAsync(SwitchMembershipCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.RefreshToken))
        {
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid refresh token.");
        }

        var stored = await refreshTokens.FindByHashAsync(SecretTokens.Hash(command.RefreshToken.Trim()), cancellationToken);
        var now = time.GetUtcNow();
        if (stored is null || stored.UserId != command.UserId || !stored.IsActive(now))
        {
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid refresh token.");
        }

        var account = await accounts.FindByIdAsync(command.UserId, cancellationToken);
        if (account is not { EmailConfirmed: true })
        {
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid refresh token.");
        }

        var membershipId = command.MembershipId ?? stored.MembershipId;
        if (membershipId is null)
        {
            var active = await memberships.ListActiveForUserAsync(command.UserId, cancellationToken);
            membershipId = active.Count == 1 ? active[0].Id : null;
        }

        if (membershipId is null)
        {
            return Result<AuthSession>.Fail(FailureCodes.NotFound, "No active membership is available.");
        }

        var membership = await memberships.FindAsync(membershipId.Value, cancellationToken);
        if (membership is null || membership.UserId != command.UserId || membership.Status != MembershipStatus.Active)
        {
            return Result<AuthSession>.Fail(FailureCodes.Forbidden, "That membership cannot be used.");
        }

        stored.Revoke(now);
        return await sessions.IssueAsync(account.Id, account.Email, membership.Id, stored.FamilyId, adoptSingleMembership: false, cancellationToken);
    }
}
