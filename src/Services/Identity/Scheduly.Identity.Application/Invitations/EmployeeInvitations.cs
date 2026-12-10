using System.Security.Cryptography;
using FluentValidation;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Identity.Application.Accounts;
using Scheduly.Identity.Application.Validation;
using Scheduly.Identity.Domain;

namespace Scheduly.Identity.Application.Invitations;

public interface IInvitationStore
{
    Task AddAsync(EmployeeInvitation invitation, CancellationToken cancellationToken);

    Task<EmployeeInvitation?> FindOpenByHashAsync(string email, string tokenHash, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}

public interface IEmployeeActivation
{
    Task<Result> ActivateAsync(Guid identityUserId, Guid businessId, CancellationToken cancellationToken);
}

public sealed record InviteEmployeeCommand(string Email, string DisplayName, Guid BusinessId);

public sealed class InviteEmployeeValidator : AbstractValidator<InviteEmployeeCommand>
{
    public InviteEmployeeValidator()
    {
        RuleFor(command => command.Email).NotEmpty().EmailAddress();
        RuleFor(command => command.DisplayName).NotEmpty().MaximumLength(120);
        RuleFor(command => command.BusinessId).NotEmpty();
    }
}

public sealed record AcceptInvitationCommand(string Email, string Token, string Password);

public sealed class AcceptInvitationValidator : AbstractValidator<AcceptInvitationCommand>
{
    public AcceptInvitationValidator()
    {
        RuleFor(command => command.Email).NotEmpty().EmailAddress();
        RuleFor(command => command.Token).NotEmpty();
        RuleFor(command => command.Password).Must(PasswordRules.IsValid).WithMessage(PasswordRules.Message);
    }
}

public sealed class InviteEmployee(
    IValidator<InviteEmployeeCommand> validator,
    IUserAccounts accounts,
    IInvitationStore invitations,
    IAccountMail mail,
    TimeProvider time)
{
    public async Task<Result<Guid>> ExecuteAsync(InviteEmployeeCommand command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<Guid>.Fail(FailureCodes.Validation, ValidationFailures.Describe(validation));
        }

        var email = command.Email.Trim().ToLowerInvariant();
        var account = await accounts.FindByEmailAsync(email, cancellationToken);
        if (account is null)
        {
            var created = await accounts.CreateAsync(email, TemporaryPassword(), cancellationToken);
            if (created.Status != CreateAccountStatus.Created || created.Account is null)
            {
                return Result<Guid>.Fail(FailureCodes.Conflict, "That email could not be invited.");
            }

            account = created.Account;
        }

        var now = time.GetUtcNow();
        var token = SecretTokens.NewRefreshToken();
        var invitation = EmployeeInvitation.Issue(
            account.Id,
            command.BusinessId,
            email,
            SecretTokens.Hash(token),
            now,
            now.AddDays(7));
        await invitations.AddAsync(invitation, cancellationToken);
        await mail.SendInvitationAsync(email, command.DisplayName.Trim(), token, cancellationToken);
        return Result<Guid>.Success(account.Id);
    }

    private static string TemporaryPassword()
    {
        return Convert.ToBase64String(RandomNumberGenerator.GetBytes(18)) + "Aa1";
    }
}

public sealed class AcceptInvitation(
    IValidator<AcceptInvitationCommand> validator,
    IUserAccounts accounts,
    IMembershipStore memberships,
    IInvitationStore invitations,
    IEmployeeActivation employees,
    TimeProvider time)
{
    public async Task<Result> ExecuteAsync(AcceptInvitationCommand command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result.Fail(FailureCodes.Validation, "Invalid or expired token.");
        }

        var email = command.Email.Trim().ToLowerInvariant();
        var invitation = await invitations.FindOpenByHashAsync(email, SecretTokens.Hash(command.Token.Trim()), cancellationToken);
        var now = time.GetUtcNow();
        if (invitation is null || invitation.ExpiresAt <= now)
        {
            return Result.Fail(FailureCodes.Validation, "Invalid or expired token.");
        }

        if (!await accounts.SetPasswordAsync(invitation.UserId, command.Password, cancellationToken)
            || !await accounts.ConfirmEmailDirectAsync(invitation.UserId, cancellationToken))
        {
            return Result.Fail(FailureCodes.Validation, "Invalid or expired token.");
        }

        var existing = await memberships.FindTenantAsync(invitation.UserId, invitation.BusinessId, cancellationToken);
        if (existing is null)
        {
            await memberships.AddAsync(
                Membership.Create(invitation.UserId, invitation.BusinessId, MembershipRole.Employee),
                cancellationToken);
        }

        var activated = await employees.ActivateAsync(invitation.UserId, invitation.BusinessId, cancellationToken);
        if (!activated.IsSuccess)
        {
            return activated;
        }

        invitation.Consume(now);
        await invitations.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}
