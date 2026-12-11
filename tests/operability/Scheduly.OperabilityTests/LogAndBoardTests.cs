using System.Diagnostics;
using Xunit;
using Scheduly.BuildingBlocks.Web;
using Serilog;
using Serilog.Core;
using Serilog.Events;
using Serilog.Formatting.Compact;

namespace Scheduly.OperabilityTests;

public sealed class LogAndBoardTests
{
    [Fact]
    public void Logs_keep_the_trace_id_and_drop_guest_secrets()
    {
        using var activity = new Activity("booking.create");
        activity.Start();
        var writer = new StringWriter();
        using var logger = new LoggerConfiguration()
            .Enrich.With<ActivityEnricher>()
            .Enrich.With<SensitiveLogEnricher>()
            .WriteTo.Sink(new JsonCapture(writer))
            .CreateLogger();

        logger.Information(
            "Appointment mail {TemplateKey} for appointment {AppointmentId} is {Status}. Guest {CustomerEmail}. Link {ManagementToken}.",
            "guest-confirmation",
            Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaaaa"),
            "sent",
            "ada.guest@example.com",
            "mgmt-token-should-not-leak");
        activity.Stop();

        var text = writer.ToString();
        Assert.Contains(activity.TraceId.ToHexString(), text, StringComparison.Ordinal);
        Assert.DoesNotContain("ada.guest@example.com", text, StringComparison.Ordinal);
        Assert.DoesNotContain("mgmt-token-should-not-leak", text, StringComparison.Ordinal);
        Assert.Contains("[redacted]", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Request_paths_hide_the_guest_token()
    {
        const string token = "mgmt-token-should-not-leak";
        var redacted = RequestPathRedactor.Redact($"/api/public/appointments/{token}/cancel");

        Assert.Equal("/api/public/appointments/{token}/cancel", redacted);
        Assert.DoesNotContain(token, redacted, StringComparison.Ordinal);
    }

    [Fact]
    public void Grafana_board_charts_the_operability_signals()
    {
        var path = Path.Combine(RepositoryRoot(), "infrastructure", "monitoring", "grafana", "dashboards", "scheduly-booking.json");
        var json = File.ReadAllText(path);

        Assert.Contains("Request rate", json, StringComparison.Ordinal);
        Assert.Contains("Booking conflicts", json, StringComparison.Ordinal);
        Assert.Contains("Outbox unpublished age", json, StringComparison.Ordinal);
        Assert.Contains("Notification failures", json, StringComparison.Ordinal);
        Assert.Contains("http_server_request_duration_seconds_count", json, StringComparison.Ordinal);
        Assert.Contains("scheduly_booking_conflicts_total", json, StringComparison.Ordinal);
        Assert.Contains("scheduly_outbox_unpublished_age_seconds", json, StringComparison.Ordinal);
        Assert.Contains("scheduly_notification_failures_total", json, StringComparison.Ordinal);
    }

    private static string RepositoryRoot()
    {
        var current = new DirectoryInfo(AppContext.BaseDirectory);
        while (current is not null)
        {
            if (File.Exists(Path.Combine(current.FullName, "Scheduly.sln")))
            {
                return current.FullName;
            }

            current = current.Parent;
        }

        throw new InvalidOperationException("Scheduly.sln was not found.");
    }

    private sealed class JsonCapture(StringWriter writer) : ILogEventSink
    {
        private readonly CompactJsonFormatter _formatter = new();

        public void Emit(LogEvent logEvent) => _formatter.Format(logEvent, writer);
    }
}
