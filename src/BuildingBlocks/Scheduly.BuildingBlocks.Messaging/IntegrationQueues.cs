using Scheduly.Contracts.V1;

namespace Scheduly.BuildingBlocks.Messaging;

public static class IntegrationQueues
{
    public const string Availability = "availability.integration";

    public const string Catalog = "catalog.integration";

    public const string Notifications = "notification.appointments";

    public static readonly (string Queue, IReadOnlyList<string> RoutingKeys)[] Subscriptions =
    [
        (Availability, EventNames.Availability),
        (Catalog, [EventNames.EmployeeDeactivated]),
        (Notifications, [EventNames.AppointmentBooked, EventNames.AppointmentCancelled, EventNames.AppointmentRescheduled]),
    ];
}
