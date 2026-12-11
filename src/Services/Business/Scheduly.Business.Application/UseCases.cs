using FluentValidation;
using Scheduly.BuildingBlocks.Application;
using Scheduly.Business.Application.Tenancy;
using Scheduly.Business.Application.Validation;
using Scheduly.Business.Domain;

namespace Scheduly.Business.Application;

public sealed class BookingPolicyDefaults
{
    public int MinimumNoticeMinutes { get; set; } = BookingPolicy.DefaultMinimumNoticeMinutes;

    public int MaximumAdvanceDays { get; set; } = BookingPolicy.DefaultMaximumAdvanceDays;

    public int SlotGridMinutes { get; set; } = BookingPolicy.DefaultSlotGridMinutes;

    public int CancelCutoffHours { get; set; } = BookingPolicy.DefaultCancelCutoffHours;

    public int RescheduleCutoffHours { get; set; } = BookingPolicy.DefaultRescheduleCutoffHours;

    public int ReminderLeadMinutes { get; set; } = BookingPolicy.DefaultReminderLeadMinutes;
}

public sealed class CreateBusiness(
    IValidator<BusinessCommand> validator,
    IBusinessRepository businesses,
    IBusinessChangeLog changes,
    IIdentityDirectory identity,
    ITenantContext tenant,
    TimeProvider time,
    BookingPolicyDefaults defaults)
{
    public async Task<Result<BusinessResponse>> ExecuteAsync(BusinessCommand command, CancellationToken cancellationToken)
    {
        if (tenant.UserId is not Guid userId)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Unauthorized, "Sign in is required.");
        }

        if (tenant.BusinessId is not null || await businesses.OwnerHasBusinessAsync(userId, cancellationToken))
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Conflict, "This account already has a business.");
        }

        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Validation, string.Join(' ', validation.Errors.Select(error => error.ErrorMessage)));
        }

        if (!SlugRules.TryNormalize(command.Slug, out var slug, out var slugError))
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Validation, slugError);
        }

        if (!TimeZoneIds.IsKnown(command.TimeZoneId))
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Validation, "Time zone is not a known IANA id.");
        }

        if (await businesses.SlugExistsAsync(slug, null, cancellationToken))
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Conflict, "Slug is already taken.");
        }

        BookingPolicy policy;
        try
        {
            var configured = defaults;
            policy = BookingPolicy.Create(
                configured.MinimumNoticeMinutes,
                configured.MaximumAdvanceDays,
                configured.SlotGridMinutes,
                configured.CancelCutoffHours,
                configured.RescheduleCutoffHours,
                configured.ReminderLeadMinutes);
        }
        catch (ArgumentException exception)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Validation, exception.Message);
        }

        var hourSpecs = command.Hours.Select(hours => (hours.Day, hours.Open, hours.Close)).ToArray();
        BusinessProfile profile;
        try
        {
            profile = BusinessProfile.Open(
                userId,
                command.Name,
                slug,
                command.Description,
                command.ContactEmail,
                command.ContactPhone,
                command.LogoUrl,
                command.CoverUrl,
                command.TimeZoneId,
                command.AddressLine1,
                command.AddressLine2,
                command.City,
                command.Region,
                command.PostalCode,
                command.Country,
                policy,
                hourSpecs,
                time.GetUtcNow());
        }
        catch (ArgumentException exception)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Validation, exception.Message);
        }

        try
        {
            await businesses.InTransactionAsync(async transactionCancellation =>
            {
                changes.Opened(profile, time.GetUtcNow());
                await businesses.AddAsync(profile, transactionCancellation);
                await businesses.SaveChangesAsync(transactionCancellation);
                try
                {
                    await identity.BindOwnerAsync(userId, profile.Id, transactionCancellation);
                }
                catch (Exception exception) when (exception is not OperationCanceledException)
                {
                    throw new OwnerBindingException(exception);
                }
            }, cancellationToken);
        }
        catch (OwnerBindingException)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Dependency, "The business could not be linked to the owner account.");
        }

        return Result<BusinessResponse>.Success(BusinessMapping.ToResponse(profile));
    }

    private sealed class OwnerBindingException(Exception inner) : Exception("The owner account could not be linked.", inner);
}

public sealed class UpdateBusiness(
    IValidator<BusinessCommand> validator,
    IBusinessRepository businesses,
    IBusinessChangeLog changes,
    ITenantContext tenant,
    TimeProvider time)
{
    public async Task<Result<BusinessResponse>> ExecuteAsync(BusinessCommand command, CancellationToken cancellationToken)
    {
        var profile = await RequireCurrentAsync(cancellationToken);
        if (profile.Failure is not null)
        {
            return Result<BusinessResponse>.Fail(profile.Failure.Code, profile.Failure.Detail);
        }

        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Validation, string.Join(' ', validation.Errors.Select(error => error.ErrorMessage)));
        }

        if (!SlugRules.TryNormalize(command.Slug, out var slug, out var slugError))
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Validation, slugError);
        }

        if (await businesses.SlugExistsAsync(slug, profile.Value!.Id, cancellationToken))
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Conflict, "Slug is already taken.");
        }

        var previousZone = profile.Value.TimeZoneId;
        try
        {
            profile.Value.UpdateProfile(
                command.Name,
                slug,
                command.Description,
                command.ContactEmail,
                command.ContactPhone,
                command.LogoUrl,
                command.CoverUrl,
                command.TimeZoneId,
                command.AddressLine1,
                command.AddressLine2,
                command.City,
                command.Region,
                command.PostalCode,
                command.Country,
                time.GetUtcNow());
        }
        catch (ArgumentException exception)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Validation, exception.Message);
        }

        if (!string.Equals(previousZone, profile.Value.TimeZoneId, StringComparison.Ordinal))
        {
            changes.HoursChanged(profile.Value, time.GetUtcNow());
        }

        await businesses.SaveChangesAsync(cancellationToken);
        return Result<BusinessResponse>.Success(BusinessMapping.ToResponse(profile.Value));
    }

    private async Task<Result<BusinessProfile>> RequireCurrentAsync(CancellationToken cancellationToken)
    {
        if (tenant.BusinessId is null)
        {
            return Result<BusinessProfile>.Fail(FailureCodes.NotFound, "No business is selected.");
        }

        var profile = await businesses.FindCurrentAsync(cancellationToken);
        if (profile is null || profile.Id != tenant.BusinessId)
        {
            return Result<BusinessProfile>.Fail(FailureCodes.NotFound, "No business is selected.");
        }

        return Result<BusinessProfile>.Success(profile);
    }
}

public sealed class ReplaceHours(IBusinessRepository businesses, IBusinessChangeLog changes, ITenantContext tenant, TimeProvider time)
{
    public async Task<Result<BusinessResponse>> ExecuteAsync(IReadOnlyList<HoursInput> hours, CancellationToken cancellationToken)
    {
        if (tenant.BusinessId is not Guid businessId)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.NotFound, "No business is selected.");
        }

        var profile = await businesses.FindCurrentAsync(cancellationToken);
        if (profile is null || profile.Id != businessId)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.NotFound, "No business is selected.");
        }

        var specs = hours.Select(item => (item.Day, item.Open, item.Close)).ToArray();
        if (!OpeningHours.TryCreateSet(profile.Id, specs, out var created, out var error))
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Validation, error);
        }

        profile.ReplaceHours(created);
        profile.Touch(time.GetUtcNow());
        changes.HoursChanged(profile, time.GetUtcNow());
        await businesses.SaveChangesAsync(cancellationToken);
        return Result<BusinessResponse>.Success(BusinessMapping.ToResponse(profile));
    }
}

public sealed class ReplacePolicy(
    IValidator<PolicyCommand> validator,
    IBusinessRepository businesses,
    IBusinessChangeLog changes,
    ITenantContext tenant,
    TimeProvider time)
{
    public async Task<Result<BusinessResponse>> ExecuteAsync(PolicyCommand command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.Validation, string.Join(' ', validation.Errors.Select(error => error.ErrorMessage)));
        }

        if (tenant.BusinessId is not Guid businessId)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.NotFound, "No business is selected.");
        }

        var profile = await businesses.FindCurrentAsync(cancellationToken);
        if (profile is null || profile.Id != businessId)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.NotFound, "No business is selected.");
        }

        var reminderLead = command.ReminderLeadMinutes ?? BookingPolicy.DefaultReminderLeadMinutes;
        profile.ReplacePolicy(
            BookingPolicy.Create(
                command.MinimumNoticeMinutes,
                command.MaximumAdvanceDays,
                command.SlotGridMinutes,
                command.CancelCutoffHours,
                command.RescheduleCutoffHours,
                reminderLead),
            time.GetUtcNow());
        changes.PolicyChanged(profile, time.GetUtcNow());
        await businesses.SaveChangesAsync(cancellationToken);
        return Result<BusinessResponse>.Success(BusinessMapping.ToResponse(profile));
    }
}

public sealed class GetCurrentBusiness(IBusinessRepository businesses, ITenantContext tenant)
{
    public async Task<Result<BusinessResponse>> ExecuteAsync(CancellationToken cancellationToken)
    {
        if (tenant.BusinessId is null)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.NotFound, "No business is selected.");
        }

        var profile = await businesses.FindCurrentAsync(cancellationToken);
        if (profile is null || profile.Id != tenant.BusinessId)
        {
            return Result<BusinessResponse>.Fail(FailureCodes.NotFound, "No business is selected.");
        }

        return Result<BusinessResponse>.Success(BusinessMapping.ToResponse(profile));
    }
}

public sealed class CheckSlug(IBusinessRepository businesses)
{
    public async Task<SlugAvailabilityResponse> ExecuteAsync(string? slug, CancellationToken cancellationToken)
    {
        if (!SlugRules.TryNormalize(slug, out var normalized, out _))
        {
            return new SlugAvailabilityResponse(slug?.Trim().ToLowerInvariant() ?? string.Empty, false);
        }

        var taken = await businesses.SlugExistsAsync(normalized, null, cancellationToken);
        return new SlugAvailabilityResponse(normalized, !taken);
    }
}

public sealed class ListBusinesses(IBusinessRepository businesses)
{
    public async Task<IReadOnlyList<AdminBusinessResponse>> ExecuteAsync(CancellationToken cancellationToken)
    {
        var profiles = await businesses.ListAllAsync(cancellationToken);
        return profiles
            .Select(profile => new AdminBusinessResponse(profile.Id, profile.Name, profile.Slug, profile.Status.ToString(), profile.TimeZoneId))
            .ToArray();
    }
}

public sealed class ChangeBusinessStatus(IBusinessRepository businesses, IBusinessChangeLog changes, TimeProvider time)
{
    public async Task<Result> ExecuteAsync(Guid businessId, bool active, CancellationToken cancellationToken)
    {
        var profile = await businesses.FindByIdAsync(businessId, cancellationToken);
        if (profile is null)
        {
            return Result.Fail(FailureCodes.NotFound, "Business was not found.");
        }

        if (active)
        {
            profile.Activate(time.GetUtcNow());
        }
        else
        {
            profile.Suspend(time.GetUtcNow());
        }

        changes.StatusChanged(profile, time.GetUtcNow());
        await businesses.SaveChangesAsync(cancellationToken);
        return Result.Success();
    }
}

public sealed class GetBookingContext(IBusinessRepository businesses)
{
    public async Task<Result<BookingContextResponse>> ExecuteAsync(Guid businessId, CancellationToken cancellationToken)
    {
        var profile = await businesses.FindByIdAsync(businessId, cancellationToken);
        if (profile is null)
        {
            return Result<BookingContextResponse>.Fail(FailureCodes.NotFound, "Business was not found.");
        }

        var response = BusinessMapping.ToResponse(profile);
        return Result<BookingContextResponse>.Success(new BookingContextResponse(
            response.Id,
            response.TimeZoneId,
            response.Status,
            profile.AcceptsBookings,
            response.Policy,
            response.Hours,
            response.Name,
            response.ContactEmail));
    }
}

public sealed class GetBusinessBySlug(IBusinessRepository businesses)
{
    public async Task<Result<PublicBusinessResponse>> ExecuteAsync(string slug, CancellationToken cancellationToken)
    {
        if (!SlugRules.TryNormalize(slug, out var normalized, out _))
        {
            return Result<PublicBusinessResponse>.Fail(FailureCodes.NotFound, "Business was not found.");
        }

        var profile = await businesses.FindBySlugAsync(normalized, cancellationToken);
        if (profile is null)
        {
            return Result<PublicBusinessResponse>.Fail(FailureCodes.NotFound, "Business was not found.");
        }

        var response = BusinessMapping.ToResponse(profile);
        return Result<PublicBusinessResponse>.Success(new PublicBusinessResponse(
            response.Id,
            response.Slug,
            profile.AcceptsBookings,
            response.Name,
            response.Status,
            response.TimeZoneId,
            response.Description,
            response.Policy));
    }
}
