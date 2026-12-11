using System.Diagnostics.Metrics;

namespace Scheduly.BuildingBlocks.Application;

public static class SchedulyMetrics
{
    public const string MeterName = "Scheduly";

    private static readonly Meter Meter = new(MeterName, "1.0.0");

    public static readonly Counter<long> BookingConflicts = Meter.CreateCounter<long>("scheduly.booking.conflicts");

    public static readonly Counter<long> NotificationFailures = Meter.CreateCounter<long>("scheduly.notification.failures");

    public static void Touch()
    {
        _ = BookingConflicts;
        _ = NotificationFailures;
    }
}
