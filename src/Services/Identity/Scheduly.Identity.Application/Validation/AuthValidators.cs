using FluentValidation;

namespace Scheduly.Identity.Application.Validation;

public static class PasswordRules
{
    public const string Message = "Password must be at least 8 characters and include an uppercase letter, a lowercase letter, and a digit.";

    public static bool IsValid(string? password)
    {
        if (string.IsNullOrEmpty(password) || password.Length < 8)
        {
            return false;
        }

        var upper = false;
        var lower = false;
        var digit = false;
        foreach (var character in password)
        {
            upper |= char.IsUpper(character);
            lower |= char.IsLower(character);
            digit |= char.IsDigit(character);
        }

        return upper && lower && digit;
    }
}

public sealed record RegisterOwnerCommand(string Email, string Password);

public sealed class RegisterOwnerValidator : AbstractValidator<RegisterOwnerCommand>
{
    public RegisterOwnerValidator()
    {
        RuleFor(command => command.Email).NotEmpty().EmailAddress();
        RuleFor(command => command.Password).Must(PasswordRules.IsValid).WithMessage(PasswordRules.Message);
    }
}

public sealed record ResetPasswordCommand(string Email, string Token, string NewPassword);

public sealed class ResetPasswordValidator : AbstractValidator<ResetPasswordCommand>
{
    public ResetPasswordValidator()
    {
        RuleFor(command => command.Email).NotEmpty().EmailAddress();
        RuleFor(command => command.Token).NotEmpty();
        RuleFor(command => command.NewPassword).Must(PasswordRules.IsValid).WithMessage(PasswordRules.Message);
    }
}

public sealed record VerifyEmailCommand(string Email, string Token);

public sealed class VerifyEmailValidator : AbstractValidator<VerifyEmailCommand>
{
    public VerifyEmailValidator()
    {
        RuleFor(command => command.Email).NotEmpty().EmailAddress();
        RuleFor(command => command.Token).NotEmpty();
    }
}

public sealed record LoginCommand(string Email, string Password);

public sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    public LoginValidator()
    {
        RuleFor(command => command.Email).NotEmpty().EmailAddress();
        RuleFor(command => command.Password).NotEmpty();
    }
}

public static class ValidationFailures
{
    public static string Describe(FluentValidation.Results.ValidationResult result)
    {
        return string.Join(' ', result.Errors.Select(error => error.ErrorMessage));
    }
}
