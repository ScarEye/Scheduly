using FluentValidation;
using Scheduly.Business.Domain;

namespace Scheduly.Business.Application.Validation;

public sealed class BusinessCommandValidator : AbstractValidator<BusinessCommand>
{
    public BusinessCommandValidator()
    {
        RuleFor(command => command.Name).NotEmpty().MaximumLength(120);
        RuleFor(command => command.Slug).NotEmpty();
        RuleFor(command => command.Description).MaximumLength(2000);
        RuleFor(command => command.TimeZoneId).NotEmpty();
        RuleFor(command => command.AddressLine1).NotEmpty().MaximumLength(200);
        RuleFor(command => command.City).NotEmpty().MaximumLength(120);
        RuleFor(command => command.Country).NotEmpty().MaximumLength(80);
        RuleFor(command => command.ContactEmail).EmailAddress().When(command => !string.IsNullOrWhiteSpace(command.ContactEmail));
        RuleFor(command => command.LogoUrl).Must(ImageUrls.IsHttps).WithMessage("Logo URL must be HTTPS.");
        RuleFor(command => command.CoverUrl).Must(ImageUrls.IsHttps).WithMessage("Cover URL must be HTTPS.");
    }
}

public sealed class PolicyCommandValidator : AbstractValidator<PolicyCommand>
{
    public PolicyCommandValidator()
    {
        RuleFor(command => command.MinimumNoticeMinutes).GreaterThan(0);
        RuleFor(command => command.MaximumAdvanceDays).GreaterThan(0);
        RuleFor(command => command.SlotGridMinutes).GreaterThan(0);
        RuleFor(command => command.CancelCutoffHours).GreaterThanOrEqualTo(0);
        RuleFor(command => command.RescheduleCutoffHours).GreaterThanOrEqualTo(0);
        RuleFor(command => command.ReminderLeadMinutes).GreaterThan(0).When(command => command.ReminderLeadMinutes is not null);
    }
}
