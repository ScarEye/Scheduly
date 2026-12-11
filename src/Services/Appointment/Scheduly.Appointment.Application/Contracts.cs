using System.Text.Json;
using System.Text.Json.Serialization;
using Scheduly.Appointment.Domain;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Appointment.Application;

public sealed record BusinessSnapshot(
    Guid BusinessId,
    string TimeZoneId,
    string Status,
    bool AcceptsBookings,
    int MinimumNoticeMinutes,
    int MaximumAdvanceDays,
    int SlotGridMinutes,
    int CancelCutoffHours,
    int RescheduleCutoffHours,
    string Name = "",
    string? ContactEmail = null,
    int ReminderLeadMinutes = 1440);

public sealed record ServiceSnapshot(
    Guid ServiceId,
    string Name,
    bool Active,
    string DurationMode,
    int? DurationMinutes,
    int? MinimumMinutes,
    int? MaximumMinutes,
    int? StepMinutes,
    int BufferBeforeMinutes,
    int BufferAfterMinutes,
    string PriceMode,
    int AmountMinor,
    string Currency,
    IReadOnlyList<Guid> EmployeeIds);

public sealed record EmployeeSnapshot(Guid EmployeeId, string Name, bool Active, Guid? IdentityUserId);

public interface IBookingFacts
{
    Task<Result<BusinessSnapshot>> GetBusinessAsync(Guid businessId, CancellationToken cancellationToken);

    Task<Result<ServiceSnapshot>> GetServiceAsync(Guid businessId, Guid serviceId, CancellationToken cancellationToken);

    Task<Result<EmployeeSnapshot>> GetEmployeeAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<EmployeeSnapshot>>> ListEmployeesAsync(Guid businessId, CancellationToken cancellationToken);

    Task<Result<IReadOnlyList<Guid>>> CandidateEmployeesAsync(
        Guid businessId,
        Guid serviceId,
        DateOnly date,
        int durationMinutes,
        DateTimeOffset start,
        CancellationToken cancellationToken);
}

public interface IBookingOverlapGate
{
    Task WaitAsync(CancellationToken cancellationToken);
}

public sealed class PassThroughBookingOverlapGate : IBookingOverlapGate
{
    public Task WaitAsync(CancellationToken cancellationToken) => Task.CompletedTask;
}

public sealed record CreateAppointmentCommand(
    Guid BusinessId,
    Guid? EmployeeId,
    Guid ServiceId,
    DateTimeOffset Start,
    int? DurationMinutes,
    int? PriceAmountMinor,
    string? OverrideReason,
    string CustomerName,
    string CustomerEmail,
    string? CustomerPhone,
    string IdempotencyKey,
    string PayloadFingerprint,
    bool Staff,
    Guid? ActorUserId,
    bool ActorIsOwner);

public sealed record ListAppointmentsQuery(
    Guid BusinessId,
    Guid ActorUserId,
    bool ActorIsOwner,
    DateTimeOffset? From,
    DateTimeOffset? To,
    string? View,
    DateOnly? Date,
    Guid? EmployeeId,
    Guid? ServiceId);

public sealed record RescheduleCommand(
    DateTimeOffset Start,
    int? DurationMinutes,
    int? PriceAmountMinor,
    string? OverrideReason,
    bool Staff,
    Guid? ActorUserId);

public sealed record AppointmentView(
    Guid Id,
    Guid BusinessId,
    Guid EmployeeId,
    string EmployeeName,
    Guid ServiceId,
    string ServiceName,
    string Status,
    string CustomerName,
    string CustomerEmail,
    string? CustomerPhone,
    DateTimeOffset VisitStart,
    DateTimeOffset VisitEnd,
    DateTimeOffset BlockedStart,
    DateTimeOffset BlockedEnd,
    string DurationMode,
    int DurationMinutes,
    int BufferBeforeMinutes,
    int BufferAfterMinutes,
    string PriceMode,
    int AmountMinor,
    string Currency,
    int CancelCutoffHours,
    int RescheduleCutoffHours,
    int MinimumNoticeMinutes,
    int MaximumAdvanceDays,
    int SlotGridMinutes,
    string TimeZoneId,
    string Channel,
    Guid? OverrideActorId,
    string? OverrideReason,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? ManagementToken);

public interface IAppointmentRepository
{
    Task<Result<AppointmentView>> CreateAsync(
        AppointmentBooking booking,
        IReadOnlyList<Guid> candidateEmployeeIds,
        IReadOnlyDictionary<Guid, string> employeeNames,
        string idempotencyKey,
        string payloadFingerprint,
        string rawToken,
        CancellationToken cancellationToken);

    Task<AppointmentBooking?> FindAsync(Guid businessId, Guid appointmentId, CancellationToken cancellationToken);

    Task<AppointmentBooking?> FindByTokenAsync(string rawToken, CancellationToken cancellationToken);

    Task<IReadOnlyList<AppointmentBooking>> ListAsync(
        Guid businessId,
        DateTimeOffset from,
        DateTimeOffset to,
        Guid? employeeId,
        Guid? serviceId,
        CancellationToken cancellationToken);

    Task<Result> SaveAsync(AppointmentBooking booking, CancellationToken cancellationToken);

    Task<IReadOnlyList<BlockedWindow>> BlockedRangesAsync(
        Guid businessId,
        Guid employeeId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<BlockSnapshot>> BlockSnapshotAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken);
}

public readonly record struct BlockedWindow(DateTimeOffset Start, DateTimeOffset End);

public readonly record struct BlockSnapshot(Guid AppointmentId, DateTimeOffset Start, DateTimeOffset End);

public static class AppointmentViews
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    public static AppointmentView From(AppointmentBooking booking, string? managementToken) => new(
        booking.Id,
        booking.BusinessId,
        booking.EmployeeId,
        booking.EmployeeName,
        booking.ServiceId,
        booking.ServiceName,
        AppointmentStatusNames.ToName(booking.Status),
        booking.CustomerName,
        booking.CustomerEmail,
        booking.CustomerPhone,
        booking.VisitStart,
        booking.VisitEnd,
        booking.BlockedStart,
        booking.BlockedEnd,
        booking.DurationMode,
        booking.DurationMinutes,
        booking.BufferBeforeMinutes,
        booking.BufferAfterMinutes,
        booking.PriceMode,
        booking.AmountMinor,
        booking.Currency,
        booking.CancelCutoffHours,
        booking.RescheduleCutoffHours,
        booking.MinimumNoticeMinutes,
        booking.MaximumAdvanceDays,
        booking.SlotGridMinutes,
        booking.TimeZoneId,
        BookingChannels.ToName(booking.Channel),
        booking.OverrideActorId,
        booking.OverrideReason,
        managementToken);

    public static string Serialize(AppointmentView view) => JsonSerializer.Serialize(view, Json);

    public static AppointmentView? Deserialize(string json) => JsonSerializer.Deserialize<AppointmentView>(json, Json);
}
