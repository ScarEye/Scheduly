using FluentValidation;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Application.Validation;

namespace Scheduly.Identity.Application.Registration;

public sealed class VerifyEmail(IValidator<VerifyEmailCommand> validator, IUserAccounts accounts)
{
    public async Task<Result> ExecuteAsync(VerifyEmailCommand command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result.Fail(FailureCodes.Validation, "Invalid or expired token.");
        }

        var account = await accounts.FindByEmailAsync(command.Email.Trim(), cancellationToken);
        if (account is null)
        {
            return Result.Fail(FailureCodes.Validation, "Invalid or expired token.");
        }

        var confirmed = await accounts.ConfirmEmailAsync(account.Id, command.Token.Trim(), cancellationToken);
        return confirmed
            ? Result.Success()
            : Result.Fail(FailureCodes.Validation, "Invalid or expired token.");
    }
}
