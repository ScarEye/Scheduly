using Scheduly.Business.Domain;

namespace Scheduly.Business.UnitTests;

public sealed class BusinessRulesTests
{
    [Theory]
    [InlineData("admin")]
    [InlineData("API")]
    [InlineData("www")]
    [InlineData("dashboard")]
    [InlineData("public")]
    [InlineData("identity")]
    [InlineData("auth")]
    [InlineData("assets")]
    [InlineData("app")]
    public void Reserved_slugs_are_rejected(string slug)
    {
        var ok = SlugRules.TryNormalize(slug, out _, out var error);

        Assert.False(ok);
        Assert.Equal("Slug is reserved.", error);
    }

    [Theory]
    [InlineData("ab")]
    [InlineData("-north")]
    [InlineData("north-")]
    [InlineData("north--salon")]
    [InlineData("North Salon")]
    public void Malformed_slugs_are_rejected(string slug)
    {
        Assert.False(SlugRules.TryNormalize(slug, out _, out _));
    }

    [Fact]
    public void A_normal_slug_is_accepted()
    {
        var ok = SlugRules.TryNormalize("North-Salon", out var slug, out var error);

        Assert.True(ok);
        Assert.Equal("north-salon", slug);
        Assert.Equal(string.Empty, error);
    }

    [Fact]
    public void Opening_hours_must_start_before_they_end_on_the_same_day()
    {
        var ok = OpeningHours.TryCreate(Guid.NewGuid(), DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(17, 0), out var hours, out var error);

        Assert.True(ok);
        Assert.NotNull(hours);
        Assert.Equal(string.Empty, error);
    }

    [Theory]
    [InlineData(17, 0, 9, 0)]
    [InlineData(9, 0, 9, 0)]
    [InlineData(22, 0, 2, 0)]
    public void Opening_hours_that_do_not_fit_one_local_day_are_rejected(int openHour, int openMinute, int closeHour, int closeMinute)
    {
        var ok = OpeningHours.TryCreate(
            Guid.NewGuid(),
            DayOfWeek.Monday,
            new TimeOnly(openHour, openMinute),
            new TimeOnly(closeHour, closeMinute),
            out _,
            out var error);

        Assert.False(ok);
        Assert.Equal("Opening time must be before closing time on the same local day.", error);
    }

    [Fact]
    public void A_day_cannot_have_two_ranges()
    {
        var businessId = Guid.NewGuid();
        var ok = OpeningHours.TryCreateSet(
            businessId,
            [
                (DayOfWeek.Monday, new TimeOnly(9, 0), new TimeOnly(12, 0)),
                (DayOfWeek.Monday, new TimeOnly(13, 0), new TimeOnly(17, 0)),
            ],
            out _,
            out var error);

        Assert.False(ok);
        Assert.Equal("Each day can have one opening range.", error);
    }

    [Fact]
    public void Unknown_time_zone_ids_are_rejected()
    {
        Assert.False(TimeZoneIds.IsKnown("Not/AZone"));
        Assert.False(TimeZoneIds.IsKnown("   "));
    }

    [Fact]
    public void Iana_time_zone_ids_are_accepted()
    {
        Assert.True(TimeZoneIds.IsKnown("Europe/Stockholm"));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("https://cdn.example/logo.png", true)]
    [InlineData("http://cdn.example/logo.png", false)]
    [InlineData("cdn.example/logo.png", false)]
    public void Image_fields_accept_only_https_urls(string? value, bool expected)
    {
        Assert.Equal(expected, ImageUrls.IsHttps(value));
    }
}
