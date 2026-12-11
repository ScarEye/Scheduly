using Scheduly.Appointment.Domain;

namespace Scheduly.Appointment.UnitTests;

public sealed class BookingRulesTests
{
    [Theory]
    [InlineData("confirmed", "completed", true, true)]
    [InlineData("confirmed", "no_show", true, true)]
    [InlineData("confirmed", "completed", false, false)]
    [InlineData("confirmed", "no_show", false, false)]
    [InlineData("confirmed", "cancelled", true, false)]
    [InlineData("cancelled", "completed", true, false)]
    [InlineData("completed", "no_show", true, false)]
    public void Status_change_follows_the_staff_table(string current, string next, bool staff, bool allowed)
    {
        Assert.True(AppointmentStatusNames.TryParse(current, out var from));
        Assert.True(AppointmentStatusNames.TryParse(next, out var to));
        Assert.Equal(allowed, StatusTransitions.TryChange(from, to, staff, out _));
    }

    [Fact]
    public void Cutoff_closes_when_now_passes_the_snapshot_deadline()
    {
        var visit = new DateTimeOffset(2026, 6, 15, 12, 0, 0, TimeSpan.Zero);
        var deadline = visit.AddHours(-24);
        Assert.True(PolicyWindow.WithinCutoff(deadline, visit, 24));
        Assert.False(PolicyWindow.WithinCutoff(deadline.AddMinutes(1), visit, 24));
    }

    [Fact]
    public void Idempotency_fingerprint_ignores_property_order_and_rejects_a_different_body()
    {
        var left = IdempotencyPayloads.Fingerprint("""{"email":"a@example.com","name":"Ada"}""");
        var right = IdempotencyPayloads.Fingerprint("""{"name":"Ada","email":"a@example.com"}""");
        var changed = IdempotencyPayloads.Fingerprint("""{"name":"Ada","email":"b@example.com"}""");
        Assert.Equal(left, right);
        Assert.NotEqual(left, changed);
    }

    [Fact]
    public void Token_hash_is_not_the_raw_token()
    {
        var raw = GuestTokens.CreateRaw();
        var hash = GuestTokens.Hash(raw);
        Assert.Equal(32, hash.Length);
        Assert.NotEqual(raw, Convert.ToBase64String(hash));
        Assert.Equal(hash, GuestTokens.Hash(raw));
    }

    [Fact]
    public void Flexible_guest_duration_off_the_step_is_rejected()
    {
        var accepted = DurationRules.TryAcceptGuest("Flexible", null, 45, 120, 15, 50, out _, out var error);
        Assert.False(accepted);
        Assert.Equal("Duration is not on the flexible grid.", error);
    }

    [Fact]
    public void Per_step_price_counts_steps_from_the_minimum()
    {
        Assert.True(PriceQuote.TryCalculate("PerStep", 1500, "Flexible", 60, 45, 15, out var price, out _));
        Assert.Equal(3000, price);
    }

    [Fact]
    public void Day_view_uses_the_business_zone()
    {
        Assert.True(PolicyWindow.TryView("day", new DateOnly(2026, 6, 15), "Europe/Stockholm", out var from, out var to, out _));
        Assert.Equal(new DateTimeOffset(2026, 6, 15, 0, 0, 0, TimeSpan.FromHours(2)), from);
        Assert.Equal(new DateTimeOffset(2026, 6, 16, 0, 0, 0, TimeSpan.FromHours(2)), to);
    }
}
