using System.Text.Json;

namespace Scheduly.Contracts.V1;

public static class EventVersions
{
    public const int Current = 1;
}

public static class EventNames
{
    public const string BusinessSuspended = nameof(BusinessSuspended);
    public const string BusinessReactivated = nameof(BusinessReactivated);
    public const string OpeningHoursChanged = nameof(OpeningHoursChanged);
    public const string BookingPolicyChanged = nameof(BookingPolicyChanged);
    public const string EmployeeDeactivated = nameof(EmployeeDeactivated);
    public const string WorkingHoursChanged = nameof(WorkingHoursChanged);
    public const string TimeOffChanged = nameof(TimeOffChanged);
    public const string ServiceChanged = nameof(ServiceChanged);
    public const string ServiceAssignmentChanged = nameof(ServiceAssignmentChanged);
    public const string AppointmentBooked = nameof(AppointmentBooked);
    public const string AppointmentCancelled = nameof(AppointmentCancelled);
    public const string AppointmentRescheduled = nameof(AppointmentRescheduled);

    public static readonly string[] Availability =
    [
        BusinessSuspended,
        BusinessReactivated,
        OpeningHoursChanged,
        BookingPolicyChanged,
        EmployeeDeactivated,
        WorkingHoursChanged,
        TimeOffChanged,
        ServiceChanged,
        ServiceAssignmentChanged,
        AppointmentBooked,
        AppointmentCancelled,
        AppointmentRescheduled,
    ];
}

public sealed record IntegrationEventEnvelope(
    Guid EventId,
    string Type,
    int Version,
    DateTimeOffset OccurredAt,
    string? CorrelationId,
    JsonElement Payload);

public sealed record LocalIntervalDto(string Day, string StartsAt, string EndsAt);

public sealed record TimeOffDto(DateTimeOffset StartsAt, DateTimeOffset EndsAt);

public sealed record BusinessSuspended(Guid EventId, Guid BusinessId, DateTimeOffset OccurredAt);

public sealed record BusinessReactivated(Guid EventId, Guid BusinessId, DateTimeOffset OccurredAt);

public sealed record OpeningHoursChanged(
    Guid EventId,
    Guid BusinessId,
    string TimeZoneId,
    bool AcceptsBookings,
    IReadOnlyList<LocalIntervalDto> Hours,
    DateTimeOffset OccurredAt);

public sealed record BookingPolicyChanged(
    Guid EventId,
    Guid BusinessId,
    string TimeZoneId,
    bool AcceptsBookings,
    int MinimumNoticeMinutes,
    int MaximumAdvanceDays,
    int SlotGridMinutes,
    DateTimeOffset OccurredAt,
    int ReminderLeadMinutes = 1440);

public sealed record EmployeeDeactivated(Guid EventId, Guid BusinessId, Guid EmployeeId, DateTimeOffset OccurredAt);

public sealed record WorkingHoursChanged(
    Guid EventId,
    Guid BusinessId,
    Guid EmployeeId,
    bool Active,
    IReadOnlyList<LocalIntervalDto> WeeklyHours,
    IReadOnlyList<LocalIntervalDto> Breaks,
    IReadOnlyList<string> Holidays,
    IReadOnlyList<TimeOffDto> TimeOff,
    DateTimeOffset OccurredAt);

public sealed record TimeOffChanged(
    Guid EventId,
    Guid BusinessId,
    Guid EmployeeId,
    bool Active,
    IReadOnlyList<LocalIntervalDto> WeeklyHours,
    IReadOnlyList<LocalIntervalDto> Breaks,
    IReadOnlyList<string> Holidays,
    IReadOnlyList<TimeOffDto> TimeOff,
    DateTimeOffset OccurredAt);

public sealed record ServiceChanged(
    Guid EventId,
    Guid BusinessId,
    Guid ServiceId,
    bool Active,
    string DurationMode,
    int? DurationMinutes,
    int? MinMinutes,
    int? MaxMinutes,
    int? StepMinutes,
    int BufferBeforeMinutes,
    int BufferAfterMinutes,
    IReadOnlyList<Guid> EmployeeIds,
    DateTimeOffset OccurredAt);

public sealed record ServiceAssignmentChanged(
    Guid EventId,
    Guid BusinessId,
    Guid ServiceId,
    IReadOnlyList<Guid> EmployeeIds,
    DateTimeOffset OccurredAt);

public sealed record AppointmentNotice(
    string GuestName,
    string GuestEmail,
    string BusinessName,
    string? BusinessEmail,
    string ServiceName,
    string EmployeeName,
    DateTimeOffset VisitStart,
    DateTimeOffset VisitEnd,
    string TimeZoneId,
    int ReminderLeadMinutes,
    string? ManagementToken);

public sealed record AppointmentBooked(
    Guid EventId,
    Guid BusinessId,
    Guid AppointmentId,
    Guid EmployeeId,
    DateTimeOffset BlockedStart,
    DateTimeOffset BlockedEnd,
    DateTimeOffset OccurredAt,
    AppointmentNotice? Notice = null);

public sealed record AppointmentCancelled(
    Guid EventId,
    Guid BusinessId,
    Guid AppointmentId,
    Guid EmployeeId,
    DateTimeOffset OccurredAt,
    AppointmentNotice? Notice = null);

public sealed record AppointmentRescheduled(
    Guid EventId,
    Guid BusinessId,
    Guid AppointmentId,
    Guid EmployeeId,
    DateTimeOffset BlockedStart,
    DateTimeOffset BlockedEnd,
    DateTimeOffset OccurredAt,
    AppointmentNotice? Notice = null);
