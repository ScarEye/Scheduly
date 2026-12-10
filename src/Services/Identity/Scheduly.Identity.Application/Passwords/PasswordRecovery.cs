using FluentValidation;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Application.Validation;

namespace Scheduly.Identity.Application.Passwords;

public sealed class ForgotPassword(IUserAccounts accounts, IAccountMail mail, IAuthRateLimiter rateLimiter)
{
    public const string GenericMessage = "If the account exists, a password reset message has been sent.";

    public async Task<Result> ExecuteAsync(string email, string clientKey, CancellationToken cancellationToken)
    {
        if (!await rateLimiter.AllowAsync("forgot-password", clientKey, cancellationToken))
        {
            return Result.Fail(FailureCodes.RateLimited, "Too many password reset attempts. Try again later.");
        }

        if (!string.IsNullOrWhiteSpace(email))
        {
            var account = await accounts.FindByEmailAsync(email.Trim(), cancellationToken);
            if (account is { EmailConfirmed: true })
            {
                var token = await accounts.CreatePasswordResetTokenAsync(account.Id, cancellationToken);
                if (!string.IsNullOrWhiteSpace(token))
                {
                    await mail.SendPasswordResetAsync(account.Email, token, cancellationToken);
                }
            }
        }

        return Result.Success();
    }
}

public sealed class ResetPassword(IValidator<ResetPasswordCommand> validator, IUserAccounts accounts)
{
    public async Task<Result> ExecuteAsync(ResetPasswordCommand command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result.Fail(FailureCodes.Validation, ValidationFailures.Describe(validation));
        }

        var account = await accounts.FindByEmailAsync(command.Email.Trim(), cancellationToken);
        if (account is null)
        {
            return Result.Fail(FailureCodes.Validation, "Invalid or expired token.");
        }

        var reset = await accounts.ResetPasswordAsync(account.Id, command.Token.Trim(), command.NewPassword, cancellationToken);
        return reset
            ? Result.Success()
            : Result.Fail(FailureCodes.Validation, "Invalid or expired token.");
    }
}
