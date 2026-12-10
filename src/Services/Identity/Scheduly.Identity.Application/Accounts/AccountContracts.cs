using Scheduly.Identity.Domain;

namespace Scheduly.Identity.Application.Accounts;

public sealed record UserAccount(Guid Id, string Email, bool EmailConfirmed);

public enum CreateAccountStatus
{
    Created,
    Duplicate,
    Invalid,
}

public sealed record CreateAccountResult(CreateAccountStatus Status, UserAccount? Account);

public interface IUserAccounts
{
    Task<UserAccount?> FindByEmailAsync(string email, CancellationToken cancellationToken);

    Task<UserAccount?> FindByIdAsync(Guid userId, CancellationToken cancellationToken);

    Task<CreateAccountResult> CreateAsync(string email, string password, CancellationToken cancellationToken);

    Task DeleteAsync(Guid userId, CancellationToken cancellationToken);

    Task<string?> CreateEmailConfirmationTokenAsync(Guid userId, CancellationToken cancellationToken);

    Task<bool> ConfirmEmailAsync(Guid userId, string token, CancellationToken cancellationToken);

    Task<bool> CheckPasswordAsync(Guid userId, string password, CancellationToken cancellationToken);

    Task<string?> CreatePasswordResetTokenAsync(Guid userId, CancellationToken cancellationToken);

    Task<bool> ResetPasswordAsync(Guid userId, string token, string newPassword, CancellationToken cancellationToken);

    Task<bool> SetPasswordAsync(Guid userId, string newPassword, CancellationToken cancellationToken);

    Task<bool> ConfirmEmailDirectAsync(Guid userId, CancellationToken cancellationToken);
}

public interface IMembershipStore
{
    Task<Membership?> FindAsync(Guid membershipId, CancellationToken cancellationToken);

    Task<Membership?> FindOwnerAsync(Guid userId, Guid businessId, CancellationToken cancellationToken);

    Task<Membership?> FindTenantAsync(Guid userId, Guid businessId, CancellationToken cancellationToken);

    Task<IReadOnlyList<Membership>> ListActiveForUserAsync(Guid userId, CancellationToken cancellationToken);

    Task AddAsync(Membership membership, CancellationToken cancellationToken);
}

public interface IRefreshTokenStore
{
    Task AddAsync(RefreshToken token, CancellationToken cancellationToken);

    Task<RefreshToken?> FindByHashAsync(string tokenHash, CancellationToken cancellationToken);

    Task RevokeFamilyAsync(Guid familyId, DateTimeOffset now, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public sealed record UserTokenSubject(Guid UserId, string Email, string? Role, Guid? BusinessId, Guid? MembershipId);

public interface IAccessTokens
{
    string CreateUserToken(UserTokenSubject subject, DateTimeOffset now);

    string CreateInternalToken(string clientId, string scope, DateTimeOffset now);

    int AccessTokenSeconds { get; }

    int InternalTokenSeconds { get; }

    TimeSpan RefreshLifetime { get; }
}

public interface IAccountMail
{
    Task SendVerificationAsync(string email, string token, CancellationToken cancellationToken);

    Task SendPasswordResetAsync(string email, string token, CancellationToken cancellationToken);

    Task SendInvitationAsync(string email, string displayName, string token, CancellationToken cancellationToken);
}

public interface IAuthRateLimiter
{
    Task<bool> AllowAsync(string action, string clientKey, CancellationToken cancellationToken);
}

public sealed record AuthSession(string AccessToken, string RefreshToken, int ExpiresIn);
