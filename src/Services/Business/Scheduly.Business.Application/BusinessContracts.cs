using Scheduly.Business.Domain;

namespace Scheduly.Business.Application;

public interface IIdentityDirectory
{
    Task BindOwnerAsync(Guid userId, Guid businessId, CancellationToken cancellationToken);
}

public interface IBusinessRepository
{
    Task AddAsync(BusinessProfile business, CancellationToken cancellationToken);

    void Remove(BusinessProfile business);

    Task<BusinessProfile?> FindCurrentAsync(CancellationToken cancellationToken);

    Task<BusinessProfile?> FindByIdAsync(Guid businessId, CancellationToken cancellationToken);

    Task<BusinessProfile?> FindBySlugAsync(string slug, CancellationToken cancellationToken);

    Task<bool> SlugExistsAsync(string slug, Guid? excludingBusinessId, CancellationToken cancellationToken);

    Task<bool> OwnerHasBusinessAsync(Guid ownerUserId, CancellationToken cancellationToken);

    Task<IReadOnlyList<BusinessProfile>> ListAllAsync(CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);

    Task InTransactionAsync(Func<CancellationToken, Task> work, CancellationToken cancellationToken);
}

public sealed record HoursInput(DayOfWeek Day, TimeOnly Open, TimeOnly Close);

public sealed record BusinessCommand(
    string Name,
    string Slug,
    string? Description,
    string? ContactEmail,
    string? ContactPhone,
    string? LogoUrl,
    string? CoverUrl,
    string TimeZoneId,
    string AddressLine1,
    string? AddressLine2,
    string City,
    string? Region,
    string? PostalCode,
    string Country,
    IReadOnlyList<HoursInput> Hours);

public sealed record PolicyCommand(
    int MinimumNoticeMinutes,
    int MaximumAdvanceDays,
    int SlotGridMinutes,
    int CancelCutoffHours,
    int RescheduleCutoffHours,
    int? ReminderLeadMinutes = null);

public sealed record HoursResponse(DayOfWeek Day, TimeOnly Open, TimeOnly Close);

public sealed record PolicyResponse(
    int MinimumNoticeMinutes,
    int MaximumAdvanceDays,
    int SlotGridMinutes,
    int CancelCutoffHours,
    int RescheduleCutoffHours,
    int ReminderLeadMinutes);

public sealed record AddressResponse(string Line1, string? Line2, string City, string? Region, string? PostalCode, string Country);

public sealed record BusinessResponse(
    Guid Id,
    Guid OwnerUserId,
    string Name,
    string Slug,
    string? Description,
    string? ContactEmail,
    string? ContactPhone,
    string? LogoUrl,
    string? CoverUrl,
    string Status,
    string TimeZoneId,
    AddressResponse Address,
    PolicyResponse Policy,
    IReadOnlyList<HoursResponse> Hours);

public sealed record AdminBusinessResponse(Guid Id, string Name, string Slug, string Status, string TimeZoneId);

public sealed record PublicBusinessResponse(
    Guid BusinessId,
    string Slug,
    bool AcceptsBookings,
    string Name,
    string Status,
    string TimeZoneId,
    string? Description,
    PolicyResponse Policy);

public sealed record BookingContextResponse(
    Guid BusinessId,
    string TimeZoneId,
    string Status,
    bool AcceptsBookings,
    PolicyResponse Policy,
    IReadOnlyList<HoursResponse> Hours,
    string Name,
    string? ContactEmail);

public sealed record SlugAvailabilityResponse(string Slug, bool Available);

public static class BusinessMapping
{
    public static BusinessResponse ToResponse(BusinessProfile profile) => new(
        profile.Id,
        profile.OwnerUserId,
        profile.Name,
        profile.Slug,
        profile.Description,
        profile.ContactEmail,
        profile.ContactPhone,
        profile.LogoUrl,
        profile.CoverUrl,
        profile.Status.ToString(),
        profile.TimeZoneId,
        new AddressResponse(profile.AddressLine1, profile.AddressLine2, profile.City, profile.Region, profile.PostalCode, profile.Country),
        new PolicyResponse(
            profile.Policy.MinimumNoticeMinutes,
            profile.Policy.MaximumAdvanceDays,
            profile.Policy.SlotGridMinutes,
            profile.Policy.CancelCutoffHours,
            profile.Policy.RescheduleCutoffHours,
            profile.Policy.ReminderLeadMinutes),
        profile.Hours
            .OrderBy(hours => hours.Day)
            .Select(hours => new HoursResponse(hours.Day, hours.OpensAt, hours.ClosesAt))
            .ToArray());
}
