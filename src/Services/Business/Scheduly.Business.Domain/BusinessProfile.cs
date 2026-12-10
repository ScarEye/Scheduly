namespace Scheduly.Business.Domain;

public sealed class BusinessProfile
{
    private readonly List<OpeningHours> _hours = [];

    private BusinessProfile()
    {
        Name = string.Empty;
        Slug = string.Empty;
        TimeZoneId = string.Empty;
        AddressLine1 = string.Empty;
        City = string.Empty;
        Country = string.Empty;
        Policy = BookingPolicy.Defaults();
    }

    public Guid Id { get; private set; }

    public Guid OwnerUserId { get; private set; }

    public string Name { get; private set; }

    public string Slug { get; private set; }

    public string? Description { get; private set; }

    public string? ContactEmail { get; private set; }

    public string? ContactPhone { get; private set; }

    public string? LogoUrl { get; private set; }

    public string? CoverUrl { get; private set; }

    public BusinessStatus Status { get; private set; }

    public string TimeZoneId { get; private set; }

    public string AddressLine1 { get; private set; }

    public string? AddressLine2 { get; private set; }

    public string City { get; private set; }

    public string? Region { get; private set; }

    public string? PostalCode { get; private set; }

    public string Country { get; private set; }

    public BookingPolicy Policy { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<OpeningHours> Hours => _hours;

    public bool AcceptsBookings => Status == BusinessStatus.Active;

    public static BusinessProfile Open(
        Guid ownerUserId,
        string name,
        string slug,
        string? description,
        string? contactEmail,
        string? contactPhone,
        string? logoUrl,
        string? coverUrl,
        string timeZoneId,
        string addressLine1,
        string? addressLine2,
        string city,
        string? region,
        string? postalCode,
        string country,
        BookingPolicy policy,
        IReadOnlyList<(DayOfWeek Day, TimeOnly OpensAt, TimeOnly ClosesAt)> hours,
        DateTimeOffset now)
    {
        var profile = new BusinessProfile
        {
            Id = Guid.NewGuid(),
            OwnerUserId = ownerUserId,
            Status = BusinessStatus.Active,
            CreatedAt = now,
            UpdatedAt = now,
            Policy = policy,
        };

        profile.Rename(name);
        profile.ChangeSlug(slug);
        profile.ChangeContact(description, contactEmail, contactPhone, logoUrl, coverUrl);
        profile.ChangeAddress(addressLine1, addressLine2, city, region, postalCode, country);
        profile.ChangeTimeZone(timeZoneId);
        if (!OpeningHours.TryCreateSet(profile.Id, hours, out var created, out var error))
        {
            throw new ArgumentException(error);
        }

        profile.ReplaceHours(created);
        return profile;
    }

    public void UpdateProfile(
        string name,
        string slug,
        string? description,
        string? contactEmail,
        string? contactPhone,
        string? logoUrl,
        string? coverUrl,
        string timeZoneId,
        string addressLine1,
        string? addressLine2,
        string city,
        string? region,
        string? postalCode,
        string country,
        DateTimeOffset now)
    {
        Rename(name);
        ChangeSlug(slug);
        ChangeContact(description, contactEmail, contactPhone, logoUrl, coverUrl);
        ChangeAddress(addressLine1, addressLine2, city, region, postalCode, country);
        ChangeTimeZone(timeZoneId);
        UpdatedAt = now;
    }

    public void ReplaceHours(IReadOnlyList<OpeningHours> hours)
    {
        var days = new HashSet<DayOfWeek>();
        foreach (var hoursRow in hours)
        {
            if (hoursRow.BusinessId != Id)
            {
                throw new ArgumentException("Opening hours belong to another business.");
            }

            if (!days.Add(hoursRow.Day))
            {
                throw new ArgumentException("Each day can have one opening range.");
            }
        }

        _hours.Clear();
        _hours.AddRange(hours);
    }

    public void ReplacePolicy(BookingPolicy policy, DateTimeOffset now)
    {
        Policy = policy;
        UpdatedAt = now;
    }

    public void Touch(DateTimeOffset now) => UpdatedAt = now;

    public void Suspend(DateTimeOffset now)
    {
        Status = BusinessStatus.Suspended;
        UpdatedAt = now;
    }

    public void Activate(DateTimeOffset now)
    {
        Status = BusinessStatus.Active;
        UpdatedAt = now;
    }

    private void Rename(string name)
    {
        var trimmed = name.Trim();
        if (trimmed.Length is < 1 or > 120)
        {
            throw new ArgumentException("Name must be 1 to 120 characters.");
        }

        Name = trimmed;
    }

    private void ChangeSlug(string slug)
    {
        if (!SlugRules.TryNormalize(slug, out var normalized, out var error) || !string.Equals(normalized, slug, StringComparison.Ordinal))
        {
            throw new ArgumentException(string.IsNullOrEmpty(error) ? "Slug is not normalized." : error);
        }

        Slug = normalized;
    }

    private void ChangeContact(string? description, string? contactEmail, string? contactPhone, string? logoUrl, string? coverUrl)
    {
        if (description is not null && description.Trim().Length > 2000)
        {
            throw new ArgumentException("Description must be 2000 characters or fewer.");
        }

        if (!ImageUrls.IsHttps(logoUrl) || !ImageUrls.IsHttps(coverUrl))
        {
            throw new ArgumentException("Image URLs must be HTTPS.");
        }

        Description = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        ContactEmail = string.IsNullOrWhiteSpace(contactEmail) ? null : contactEmail.Trim();
        ContactPhone = string.IsNullOrWhiteSpace(contactPhone) ? null : contactPhone.Trim();
        LogoUrl = string.IsNullOrWhiteSpace(logoUrl) ? null : logoUrl.Trim();
        CoverUrl = string.IsNullOrWhiteSpace(coverUrl) ? null : coverUrl.Trim();
    }

    private void ChangeAddress(string addressLine1, string? addressLine2, string city, string? region, string? postalCode, string country)
    {
        if (string.IsNullOrWhiteSpace(addressLine1) || string.IsNullOrWhiteSpace(city) || string.IsNullOrWhiteSpace(country))
        {
            throw new ArgumentException("Address line, city, and country are required.");
        }

        AddressLine1 = addressLine1.Trim();
        AddressLine2 = string.IsNullOrWhiteSpace(addressLine2) ? null : addressLine2.Trim();
        City = city.Trim();
        Region = string.IsNullOrWhiteSpace(region) ? null : region.Trim();
        PostalCode = string.IsNullOrWhiteSpace(postalCode) ? null : postalCode.Trim();
        Country = country.Trim();
    }

    private void ChangeTimeZone(string timeZoneId)
    {
        var trimmed = timeZoneId.Trim();
        if (!TimeZoneIds.IsKnown(trimmed))
        {
            throw new ArgumentException("Time zone is not a known IANA id.");
        }

        TimeZoneId = trimmed;
    }
}
