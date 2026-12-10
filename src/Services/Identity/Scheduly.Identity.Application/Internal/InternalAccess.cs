using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Domain;

namespace Scheduly.Identity.Application.Internal;

public sealed record InternalClient(string Secret, IReadOnlyList<string> Scopes);

public interface IInternalClients
{
    InternalClient? Find(string clientId);
}

public sealed record IssueInternalTokenCommand(string ClientId, string ClientSecret, string Scope);

public sealed class IssueInternalToken(IInternalClients clients, IAccessTokens tokens, TimeProvider time)
{
    public Result<AuthSession> Execute(IssueInternalTokenCommand command)
    {
        var client = clients.Find(command.ClientId);
        if (client is null || !FixedEquals(client.Secret, command.ClientSecret))
        {
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid client credentials.");
        }

        if (string.IsNullOrWhiteSpace(command.Scope) || !client.Scopes.Contains(command.Scope, StringComparer.Ordinal))
        {
            return Result<AuthSession>.Fail(FailureCodes.Forbidden, "The client cannot request that scope.");
        }

        var access = tokens.CreateInternalToken(command.ClientId, command.Scope, time.GetUtcNow());
        return Result<AuthSession>.Success(new AuthSession(access, string.Empty, tokens.InternalTokenSeconds));
    }

    private static bool FixedEquals(string left, string right)
    {
        var leftBytes = System.Text.Encoding.UTF8.GetBytes(left);
        var rightBytes = System.Text.Encoding.UTF8.GetBytes(right ?? string.Empty);
        return leftBytes.Length == rightBytes.Length && System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(leftBytes, rightBytes);
    }
}

public sealed record BindMembershipCommand(Guid UserId, Guid BusinessId, string Role);

public sealed class BindMembership(IUserAccounts accounts, IMembershipStore memberships)
{
    public async Task<Result> ExecuteAsync(BindMembershipCommand command, CancellationToken cancellationToken)
    {
        if (!string.Equals(command.Role, AccountRoles.BusinessOwner, StringComparison.Ordinal))
        {
            return Result.Fail(FailureCodes.Validation, "Only an owner membership can be bound.");
        }

        if (command.UserId == Guid.Empty || command.BusinessId == Guid.Empty)
        {
            return Result.Fail(FailureCodes.Validation, "User and business are required.");
        }

        var account = await accounts.FindByIdAsync(command.UserId, cancellationToken);
        if (account is not { EmailConfirmed: true })
        {
            return Result.Fail(FailureCodes.Validation, "The owner email must be verified first.");
        }

        var existing = await memberships.FindOwnerAsync(command.UserId, command.BusinessId, cancellationToken);
        if (existing is not null)
        {
            return Result.Success();
        }

        await memberships.AddAsync(Membership.Create(command.UserId, command.BusinessId, MembershipRole.BusinessOwner), cancellationToken);
        return Result.Success();
    }
}
