using System.Globalization;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Scheduly.Notification.Application;

public static class MailAddresses
{
    public static string Hash(string email)
    {
        var bytes = SHA256.HashData(Encoding.UTF8.GetBytes(email.Trim().ToLowerInvariant()));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

    public static string Redact(string email)
    {
        var trimmed = email.Trim();
        var at = trimmed.IndexOf('@');
        if (at <= 0)
        {
            return "***";
        }

        return trimmed[0] + "***" + trimmed[at..];
    }
}

public static class MessageComposer
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static RenderedMail Render(string templateKey, AppointmentMailRequest request, string? token, string publicBaseUrl, string to)
    {
        var manage = string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(publicBaseUrl)
            ? string.Empty
            : $"{publicBaseUrl.TrimEnd('/')}/{token}";
        var values = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["guestName"] = request.GuestName,
            ["businessName"] = request.BusinessName,
            ["serviceName"] = request.ServiceName,
            ["employeeName"] = request.EmployeeName,
            ["when"] = Format(request.VisitStart, request.TimeZoneId),
            ["manageUrl"] = manage,
            ["manageLine"] = string.IsNullOrEmpty(manage) ? string.Empty : $"Manage your booking: {manage}",
        };
        return new RenderedMail(to, Subject(templateKey, request.BusinessName), Apply(Read($"{templateKey}.txt"), values, html: false), Apply(Read($"{templateKey}.html"), values, html: true));
    }

    public static string Pack(RenderedMail mail) => JsonSerializer.Serialize(mail, Json);

    public static RenderedMail Unpack(string json)
    {
        var mail = JsonSerializer.Deserialize<RenderedMail>(json, Json);
        if (mail is null || string.IsNullOrWhiteSpace(mail.To))
        {
            throw new InvalidOperationException("Stored mail could not be read.");
        }

        return mail;
    }

    private static string Subject(string templateKey, string businessName)
    {
        var business = string.IsNullOrWhiteSpace(businessName) ? "your booking" : businessName.Trim();
        return templateKey switch
        {
            MailTemplates.GuestConfirmation => $"Your booking with {business}",
            MailTemplates.BusinessNotice => "New booking",
            MailTemplates.GuestCancellation => $"Booking cancelled at {business}",
            MailTemplates.BusinessCancellation => "Booking cancelled",
            MailTemplates.GuestReschedule => $"Booking moved at {business}",
            MailTemplates.BusinessReschedule => "Booking moved",
            MailTemplates.GuestReminder => $"Reminder from {business}",
            _ => "Scheduly booking",
        };
    }

    private static string Format(DateTimeOffset instant, string? timeZoneId)
    {
        if (!string.IsNullOrWhiteSpace(timeZoneId) && TimeZoneInfo.TryFindSystemTimeZoneById(timeZoneId, out var zone))
        {
            return TimeZoneInfo.ConvertTime(instant, zone).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        }

        return instant.ToString("yyyy-MM-dd HH:mm zzz", CultureInfo.InvariantCulture);
    }

    private static string Apply(string template, IReadOnlyDictionary<string, string> values, bool html)
    {
        var result = template;
        foreach (var pair in values)
        {
            var value = html ? WebUtility.HtmlEncode(pair.Value) : pair.Value;
            result = result.Replace("{{" + pair.Key + "}}", value, StringComparison.Ordinal);
        }

        return result;
    }

    private static string Read(string fileName)
    {
        var name = $"Scheduly.Notification.Application.Templates.{fileName}";
        using var stream = typeof(MessageComposer).Assembly.GetManifestResourceStream(name);
        if (stream is null)
        {
            throw new InvalidOperationException("Mail template is missing.");
        }

        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}
