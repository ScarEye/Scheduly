using System.Diagnostics.Metrics;

namespace Scheduly.BuildingBlocks.Messaging;

public static class OutboxMetrics
{
    public const string MeterName = "Scheduly";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    private static double _unpublishedAgeSeconds;

    static OutboxMetrics()
    {
        Meter.CreateObservableGauge(
            "scheduly.outbox.unpublished_age",
            () => _unpublishedAgeSeconds,
            unit: "s",
            description: "Age of the oldest outbox row that has not been published.");
    }

    public static void Touch() => _ = _unpublishedAgeSeconds;

    public static void RecordUnpublishedAge(double seconds) => _unpublishedAgeSeconds = seconds < 0 ? 0 : seconds;
}
