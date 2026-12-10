using FluentValidation;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Application.Validation;

namespace Scheduly.Identity.Application.Sessions;

public sealed class Login(
    IValidator<LoginCommand> validator,
    IUserAccounts accounts,
    IAuthRateLimiter rateLimiter,
    SessionIssuer sessions)
{
    public async Task<Result<AuthSession>> ExecuteAsync(LoginCommand command, string clientKey, CancellationToken cancellationToken)
    {
        if (!await rateLimiter.AllowAsync("login", clientKey, cancellationToken))
        {
            return Result<AuthSession>.Fail(FailureCodes.RateLimited, "Too many sign-in attempts. Try again later.");
        }

        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid email or password.");
        }

        var account = await accounts.FindByEmailAsync(command.Email.Trim(), cancellationToken);
        if (account is not { EmailConfirmed: true })
        {
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid email or password.");
        }

        var passwordMatches = await accounts.CheckPasswordAsync(account.Id, command.Password, cancellationToken);
        if (!passwordMatches)
        {
            return Result<AuthSession>.Fail(FailureCodes.Unauthorized, "Invalid email or password.");
        }

        return await sessions.IssueAsync(account.Id, account.Email, null, null, adoptSingleMembership: true, cancellationToken);
    }
}
