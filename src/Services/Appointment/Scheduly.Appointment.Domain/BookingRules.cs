using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Scheduly.Appointment.Domain;

public enum AppointmentStatus
{
    Pending = 1,
    Confirmed = 2,
    Cancelled = 3,
    Completed = 4,
    NoShow = 5,
}

public enum BookingChannel
{
    Guest = 1,
    Staff = 2,
}

public static class AppointmentStatusNames
{
    public static string ToName(AppointmentStatus status) => status switch
    {
        AppointmentStatus.Pending => "pending",
        AppointmentStatus.Confirmed => "confirmed",
        AppointmentStatus.Cancelled => "cancelled",
        AppointmentStatus.Completed => "completed",
        AppointmentStatus.NoShow => "no_show",
        _ => throw new ArgumentOutOfRangeException(nameof(status)),
    };

    public static bool TryParse(string? value, out AppointmentStatus status)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "pending":
                status = AppointmentStatus.Pending;
                return true;
            case "confirmed":
                status = AppointmentStatus.Confirmed;
                return true;
            case "cancelled":
                status = AppointmentStatus.Cancelled;
                return true;
            case "completed":
                status = AppointmentStatus.Completed;
                return true;
            case "noshow":
            case "no_show":
            case "no-show":
                status = AppointmentStatus.NoShow;
                return true;
            default:
                status = default;
                return false;
        }
    }
}

public static class BookingChannels
{
    public static string ToName(BookingChannel channel) => channel == BookingChannel.Guest ? "guest" : "staff";

    public static bool TryParse(string? value, out BookingChannel channel)
    {
        if (string.Equals(value, "guest", StringComparison.OrdinalIgnoreCase))
        {
            channel = BookingChannel.Guest;
            return true;
        }

        if (string.Equals(value, "staff", StringComparison.OrdinalIgnoreCase))
        {
            channel = BookingChannel.Staff;
            return true;
        }

        channel = default;
        return false;
    }
}

public static class StatusTransitions
{
    public static bool TryChange(AppointmentStatus current, AppointmentStatus next, bool staff, out string error)
    {
        if (!staff)
        {
            error = "Guests cannot change appointment status.";
            return false;
        }

        if (current != AppointmentStatus.Confirmed)
        {
            error = "Only a confirmed appointment can change status.";
            return false;
        }

        if (next is AppointmentStatus.Completed or AppointmentStatus.NoShow)
        {
            error = string.Empty;
            return true;
        }

        error = "Status can be set to completed or no-show.";
        return false;
    }
}

public static class PolicyWindow
{
    public static bool WithinCutoff(DateTimeOffset now, DateTimeOffset visitStart, int cutoffHours) =>
        now <= visitStart.AddHours(-cutoffHours);

    public static bool IsBookable(DateTimeOffset now, DateTimeOffset start, int minimumNoticeMinutes, int maximumAdvanceDays) =>
        start >= now.AddMinutes(minimumNoticeMinutes) && start <= now.AddDays(maximumAdvanceDays);

    public static bool TryZone(string? timeZoneId, out TimeZoneInfo zone)
    {
        zone = TimeZoneInfo.Utc;
        return !string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId.Trim(), out zone!);
    }

    public static bool OnGrid(DateTimeOffset start, string timeZoneId, int slotGridMinutes, out string error)
    {
        if (slotGridMinutes <= 0)
        {
            error = "Slot grid must be positive.";
            return false;
        }

        if (!TryZone(timeZoneId, out var zone))
        {
            error = "Time zone is not recognized.";
            return false;
        }

        var local = TimeZoneInfo.ConvertTime(start, zone);
        var minuteOfDay = (local.Hour * 60) + local.Minute;
        if (local.Second != 0 || local.Millisecond != 0 || minuteOfDay % slotGridMinutes != 0)
        {
            error = "Start time is not on the slot grid.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    public static bool TryLocalDate(DateTimeOffset start, string timeZoneId, out DateOnly date, out string error)
    {
        date = default;
        if (!TryZone(timeZoneId, out var zone))
        {
            error = "Time zone is not recognized.";
            return false;
        }

        var local = TimeZoneInfo.ConvertTime(start, zone);
        date = DateOnly.FromDateTime(local.DateTime);
        error = string.Empty;
        return true;
    }

    public static bool TryView(string? view, DateOnly date, string timeZoneId, out DateTimeOffset from, out DateTimeOffset to, out string error)
    {
        from = default;
        to = default;
        var normalized = view?.Trim().ToLowerInvariant();
        DateOnly endDate;
        switch (normalized)
        {
            case "day":
                endDate = date.AddDays(1);
                break;
            case "week":
                endDate = date.AddDays(7);
                break;
            case "month":
                endDate = date.AddMonths(1);
                break;
            default:
                error = "View must be day, week, or month.";
                return false;
        }

        if (!TryZone(timeZoneId, out var zone) || !TryMidnight(date, zone, out from) || !TryMidnight(endDate, zone, out to) || from >= to)
        {
            error = "That calendar window is not valid in the business time zone.";
            return false;
        }

        error = string.Empty;
        return true;
    }

    private static bool TryMidnight(DateOnly date, TimeZoneInfo zone, out DateTimeOffset instant)
    {
        var local = DateTime.SpecifyKind(date.ToDateTime(TimeOnly.MinValue), DateTimeKind.Unspecified);
        if (zone.IsInvalidTime(local))
        {
            instant = default;
            return false;
        }

        if (zone.IsAmbiguousTime(local))
        {
            var offset = zone.GetAmbiguousTimeOffsets(local).Min();
            instant = new DateTimeOffset(local, offset);
            return true;
        }

        instant = new DateTimeOffset(local, zone.GetUtcOffset(local));
        return true;
    }
}

public static class DurationRules
{
    public static bool TryAcceptGuest(
        string? durationMode,
        int? fixedMinutes,
        int? minimumMinutes,
        int? maximumMinutes,
        int? stepMinutes,
        int? requestedMinutes,
        out int durationMinutes,
        out string error)
    {
        durationMinutes = 0;
        if (string.Equals(durationMode, "Fixed", StringComparison.OrdinalIgnoreCase))
        {
            if (fixedMinutes is not int minutes || minutes <= 0)
            {
                error = "A fixed service requires a positive duration.";
                return false;
            }

            if (requestedMinutes is int requested && requested != minutes)
            {
                error = "Duration does not match the fixed service.";
                return false;
            }

            durationMinutes = minutes;
            error = string.Empty;
            return true;
        }

        if (!string.Equals(durationMode, "Flexible", StringComparison.OrdinalIgnoreCase))
        {
            error = "Duration mode is not supported.";
            return false;
        }

        if (requestedMinutes is not int flexible)
        {
            error = "A flexible service requires a duration.";
            return false;
        }

        if (minimumMinutes is not int minimum || maximumMinutes is not int maximum || stepMinutes is not int step)
        {
            error = "Flexible duration is incomplete.";
            return false;
        }

        if (flexible < minimum || flexible > maximum || (flexible - minimum) % step != 0)
        {
            error = "Duration is not on the flexible grid.";
            return false;
        }

        durationMinutes = flexible;
        error = string.Empty;
        return true;
    }

    public static bool TryAcceptStaff(int minutes, out string error)
    {
        if (minutes is <= 0 or > 1440)
        {
            error = "Duration must be between 1 and 1440 minutes.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public static class PriceQuote
{
    public static bool TryCalculate(
        string? priceMode,
        int amountMinor,
        string? durationMode,
        int durationMinutes,
        int? minimumMinutes,
        int? stepMinutes,
        out int price,
        out string error)
    {
        price = 0;
        if (amountMinor < 0)
        {
            error = "Price must be a non-negative number of minor units.";
            return false;
        }

        if (string.Equals(priceMode, "Fixed", StringComparison.OrdinalIgnoreCase))
        {
            price = amountMinor;
            error = string.Empty;
            return true;
        }

        if (!string.Equals(priceMode, "PerStep", StringComparison.OrdinalIgnoreCase))
        {
            error = "Price mode is not supported.";
            return false;
        }

        var steps = 1;
        if (string.Equals(durationMode, "Flexible", StringComparison.OrdinalIgnoreCase))
        {
            if (minimumMinutes is not int minimum || stepMinutes is not int step || step <= 0 || (durationMinutes - minimum) % step != 0)
            {
                error = "A price override is required when the duration leaves the step grid.";
                return false;
            }

            steps = ((durationMinutes - minimum) / step) + 1;
        }
        else if (stepMinutes is int fixedStep && fixedStep > 0)
        {
            if (durationMinutes % fixedStep != 0)
            {
                error = "A price override is required when the duration leaves the step grid.";
                return false;
            }

            steps = durationMinutes / fixedStep;
        }

        if (steps <= 0)
        {
            error = "Price steps must be positive.";
            return false;
        }

        try
        {
            price = checked(steps * amountMinor);
        }
        catch (OverflowException)
        {
            error = "Price is too large.";
            return false;
        }

        error = string.Empty;
        return true;
    }
}

public static class GuestTokens
{
    public static string CreateRaw() => Base64Url(RandomNumberGenerator.GetBytes(32));

    public static byte[] Hash(string rawToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(rawToken);
        return SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
    }

    private static string Base64Url(byte[] bytes) =>
        Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

public static class IdempotencyPayloads
{
    public static string Fingerprint(string json)
    {
        using var document = JsonDocument.Parse(json);
        var canonical = Canonical(document.RootElement);
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(canonical)));
    }

    public static bool Same(string leftHash, string rightHash) =>
        string.Equals(leftHash, rightHash, StringComparison.OrdinalIgnoreCase);

    private static string Canonical(JsonElement element)
    {
        switch (element.ValueKind)
        {
            case JsonValueKind.Object:
                var properties = element.EnumerateObject().OrderBy(property => property.Name, StringComparer.Ordinal).ToArray();
                var objects = new StringBuilder();
                objects.Append('{');
                for (var index = 0; index < properties.Length; index++)
                {
                    if (index > 0)
                    {
                        objects.Append(',');
                    }

                    objects.Append(JsonSerializer.Serialize(properties[index].Name));
                    objects.Append(':');
                    objects.Append(Canonical(properties[index].Value));
                }

                objects.Append('}');
                return objects.ToString();
            case JsonValueKind.Array:
                var arrays = new StringBuilder();
                arrays.Append('[');
                var itemIndex = 0;
                foreach (var item in element.EnumerateArray())
                {
                    if (itemIndex++ > 0)
                    {
                        arrays.Append(',');
                    }

                    arrays.Append(Canonical(item));
                }

                arrays.Append(']');
                return arrays.ToString();
            default:
                return element.GetRawText();
        }
    }
}
