using FluentValidation;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Application.Validation;

namespace Scheduly.Identity.Application.Registration;

public sealed class RegisterOwner(
    IValidator<RegisterOwnerCommand> validator,
    IUserAccounts accounts,
    IAccountMail mail,
    IAuthRateLimiter rateLimiter)
{
    public const string GenericMessage = "If the email can be registered, a verification message has been sent.";

    public async Task<Result> ExecuteAsync(RegisterOwnerCommand command, string clientKey, CancellationToken cancellationToken)
    {
        if (!await rateLimiter.AllowAsync("register", clientKey, cancellationToken))
        {
            return Result.Fail(FailureCodes.RateLimited, "Too many registration attempts. Try again later.");
        }

        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result.Fail(FailureCodes.Validation, ValidationFailures.Describe(validation));
        }

        var email = command.Email.Trim();
        var existing = await accounts.FindByEmailAsync(email, cancellationToken);
        if (existing is { EmailConfirmed: true })
        {
            return Result.Success();
        }

        if (existing is not null)
        {
            await SendVerificationAsync(existing.Id, existing.Email, cancellationToken);
            return Result.Success();
        }

        var created = await accounts.CreateAsync(email, command.Password, cancellationToken);
        if (created.Status == CreateAccountStatus.Duplicate)
        {
            return Result.Success();
        }

        if (created.Status != CreateAccountStatus.Created || created.Account is null)
        {
            return Result.Fail(FailureCodes.Validation, PasswordRules.Message);
        }

        try
        {
            await SendVerificationAsync(created.Account.Id, created.Account.Email, cancellationToken);
        }
        catch (Exception)
        {
            await accounts.DeleteAsync(created.Account.Id, cancellationToken);
            return Result.Fail(FailureCodes.Dependency, "The verification message could not be sent.");
        }

        return Result.Success();
    }

    private async Task SendVerificationAsync(Guid userId, string email, CancellationToken cancellationToken)
    {
        var token = await accounts.CreateEmailConfirmationTokenAsync(userId, cancellationToken);
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("Email confirmation token was not created.");
        }

        await mail.SendVerificationAsync(email, token, cancellationToken);
    }
}
