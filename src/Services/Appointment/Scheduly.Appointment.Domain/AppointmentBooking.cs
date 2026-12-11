using System.Security.Cryptography;

namespace Scheduly.Appointment.Domain;

public sealed record AppointmentChange(
    Guid Id,
    AppointmentStatus Status,
    DateTimeOffset VisitStart,
    DateTimeOffset VisitEnd,
    DateTimeOffset? PreviousVisitStart,
    DateTimeOffset? PreviousVisitEnd,
    DateTimeOffset ChangedAt,
    BookingChannel Channel,
    Guid? ActorId,
    string? Reason);

public sealed class AppointmentBooking
{
    private readonly List<AppointmentChange> _uncommitted = [];

    private AppointmentBooking()
    {
        EmployeeName = string.Empty;
        ServiceName = string.Empty;
        DurationMode = string.Empty;
        PriceMode = string.Empty;
        Currency = string.Empty;
        TimeZoneId = string.Empty;
        BusinessName = string.Empty;
        CustomerName = string.Empty;
        CustomerEmail = string.Empty;
        TokenHash = [];
    }

    public Guid Id { get; private set; }

    public Guid BusinessId { get; private set; }

    public Guid EmployeeId { get; private set; }

    public string EmployeeName { get; private set; }

    public Guid ServiceId { get; private set; }

    public string ServiceName { get; private set; }

    public AppointmentStatus Status { get; private set; }

    public string CustomerName { get; private set; }

    public string CustomerEmail { get; private set; }

    public string? CustomerPhone { get; private set; }

    public DateTimeOffset VisitStart { get; private set; }

    public DateTimeOffset VisitEnd { get; private set; }

    public DateTimeOffset BlockedStart { get; private set; }

    public DateTimeOffset BlockedEnd { get; private set; }

    public string DurationMode { get; private set; }

    public int DurationMinutes { get; private set; }

    public int? CatalogDurationMinutes { get; private set; }

    public int? MinimumMinutes { get; private set; }

    public int? MaximumMinutes { get; private set; }

    public int? StepMinutes { get; private set; }

    public int BufferBeforeMinutes { get; private set; }

    public int BufferAfterMinutes { get; private set; }

    public string PriceMode { get; private set; }

    public int AmountMinor { get; private set; }

    public string Currency { get; private set; }

    public int CancelCutoffHours { get; private set; }

    public int RescheduleCutoffHours { get; private set; }

    public int MinimumNoticeMinutes { get; private set; }

    public int MaximumAdvanceDays { get; private set; }

    public int SlotGridMinutes { get; private set; }

    public string TimeZoneId { get; private set; }

    public string BusinessName { get; private set; }

    public string? BusinessContactEmail { get; private set; }

    public int ReminderLeadMinutes { get; private set; }

    public BookingChannel Channel { get; private set; }

    public Guid? OverrideActorId { get; private set; }

    public string? OverrideReason { get; private set; }

    public byte[] TokenHash { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    internal bool Persisted { get; private set; }

    internal IReadOnlyList<AppointmentChange> Uncommitted => _uncommitted;

    public static bool TryCreate(
        Guid businessId,
        Guid employeeId,
        string employeeName,
        Guid serviceId,
        string serviceName,
        string durationMode,
        int durationMinutes,
        int? catalogDurationMinutes,
        int? minimumMinutes,
        int? maximumMinutes,
        int? stepMinutes,
        int bufferBeforeMinutes,
        int bufferAfterMinutes,
        string priceMode,
        int amountMinor,
        string currency,
        int cancelCutoffHours,
        int rescheduleCutoffHours,
        int minimumNoticeMinutes,
        int maximumAdvanceDays,
        int slotGridMinutes,
        string timeZoneId,
        BookingChannel channel,
        Guid? overrideActorId,
        string? overrideReason,
        string customerName,
        string customerEmail,
        string? customerPhone,
        DateTimeOffset start,
        DateTimeOffset now,
        out AppointmentBooking? booking,
        out string rawToken,
        out string error)
    {
        booking = null;
        rawToken = string.Empty;
        var name = customerName.Trim();
        var email = customerEmail.Trim();
        var phone = string.IsNullOrWhiteSpace(customerPhone) ? null : customerPhone.Trim();
        if (businessId == Guid.Empty || employeeId == Guid.Empty || serviceId == Guid.Empty)
        {
            error = "Business, employee, and service are required.";
            return false;
        }

        if (name.Length is 0 or > 120 || email.Length is 0 or > 200 || !email.Contains('@', StringComparison.Ordinal))
        {
            error = "Customer name and email are required.";
            return false;
        }

        if (phone is not null && phone.Length > 40)
        {
            error = "Phone must be 40 characters or fewer.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(employeeName) || string.IsNullOrWhiteSpace(serviceName) || string.IsNullOrWhiteSpace(timeZoneId))
        {
            error = "Employee, service, and time zone snapshots are required.";
            return false;
        }

        if (durationMinutes <= 0 || bufferBeforeMinutes < 0 || bufferAfterMinutes < 0 || amountMinor < 0)
        {
            error = "Duration, buffers, and price must be valid.";
            return false;
        }

        if (cancelCutoffHours < 0 || rescheduleCutoffHours < 0 || minimumNoticeMinutes < 0 || maximumAdvanceDays <= 0 || slotGridMinutes <= 0)
        {
            error = "Policy snapshot is incomplete.";
            return false;
        }

        if (string.IsNullOrWhiteSpace(currency) || currency.Trim().Length != 3)
        {
            error = "Currency must be an ISO 4217 code.";
            return false;
        }

        var visitEnd = start.AddMinutes(durationMinutes);
        var blockedStart = start.AddMinutes(-bufferBeforeMinutes);
        var blockedEnd = visitEnd.AddMinutes(bufferAfterMinutes);
        if (start >= visitEnd || blockedStart >= blockedEnd || blockedStart > start || blockedEnd < visitEnd)
        {
            error = "The blocked range must cover the visit.";
            return false;
        }

        rawToken = GuestTokens.CreateRaw();
        var hash = GuestTokens.Hash(rawToken);
        if (EncodingEquals(hash, rawToken))
        {
            error = "Token hash must not store the raw token.";
            return false;
        }

        booking = new AppointmentBooking
        {
            Id = Guid.NewGuid(),
            BusinessId = businessId,
            EmployeeId = employeeId,
            EmployeeName = employeeName.Trim(),
            ServiceId = serviceId,
            ServiceName = serviceName.Trim(),
            Status = AppointmentStatus.Confirmed,
            CustomerName = name,
            CustomerEmail = email,
            CustomerPhone = phone,
            VisitStart = start,
            VisitEnd = visitEnd,
            BlockedStart = blockedStart,
            BlockedEnd = blockedEnd,
            DurationMode = durationMode.Trim(),
            DurationMinutes = durationMinutes,
            CatalogDurationMinutes = catalogDurationMinutes,
            MinimumMinutes = minimumMinutes,
            MaximumMinutes = maximumMinutes,
            StepMinutes = stepMinutes,
            BufferBeforeMinutes = bufferBeforeMinutes,
            BufferAfterMinutes = bufferAfterMinutes,
            PriceMode = priceMode.Trim(),
            AmountMinor = amountMinor,
            Currency = currency.Trim().ToUpperInvariant(),
            CancelCutoffHours = cancelCutoffHours,
            RescheduleCutoffHours = rescheduleCutoffHours,
            MinimumNoticeMinutes = minimumNoticeMinutes,
            MaximumAdvanceDays = maximumAdvanceDays,
            SlotGridMinutes = slotGridMinutes,
            TimeZoneId = timeZoneId.Trim(),
            BusinessName = string.Empty,
            ReminderLeadMinutes = DefaultReminderLeadMinutes,
            Channel = channel,
            OverrideActorId = overrideActorId,
            OverrideReason = string.IsNullOrWhiteSpace(overrideReason) ? null : overrideReason.Trim(),
            TokenHash = hash,
            CreatedAt = now,
        };
        booking.PrepareForEmployee(employeeId, booking.EmployeeName);
        error = string.Empty;
        return true;
    }

    public const int DefaultReminderLeadMinutes = 24 * 60;

    public void RememberNotice(string? businessName, string? contactEmail, int reminderLeadMinutes)
    {
        BusinessName = businessName?.Trim() ?? string.Empty;
        BusinessContactEmail = string.IsNullOrWhiteSpace(contactEmail) ? null : contactEmail.Trim();
        ReminderLeadMinutes = reminderLeadMinutes > 0 ? reminderLeadMinutes : DefaultReminderLeadMinutes;
    }

    public bool TryCancel(DateTimeOffset now, BookingChannel channel, Guid? actorId, out string error)
    {
        if (Status != AppointmentStatus.Confirmed)
        {
            error = "Only a confirmed appointment can be cancelled.";
            return false;
        }

        if (!PolicyWindow.WithinCutoff(now, VisitStart, CancelCutoffHours))
        {
            error = "The cancellation window has closed.";
            return false;
        }

        Status = AppointmentStatus.Cancelled;
        AddChange(now, channel, actorId, "cancelled", previousStart: null, previousEnd: null);
        error = string.Empty;
        return true;
    }

    public bool TryReschedule(
        DateTimeOffset start,
        int durationMinutes,
        int amountMinor,
        bool staffOverride,
        string? reason,
        Guid? actorId,
        DateTimeOffset now,
        BookingChannel channel,
        out string error)
    {
        error = string.Empty;
        if (Status != AppointmentStatus.Confirmed)
        {
            error = "Only a confirmed appointment can be rescheduled.";
            return false;
        }

        if (!PolicyWindow.WithinCutoff(now, VisitStart, RescheduleCutoffHours))
        {
            error = "The reschedule window has closed.";
            return false;
        }

        if (durationMinutes != DurationMinutes)
        {
            if (staffOverride)
            {
                if (!DurationRules.TryAcceptStaff(durationMinutes, out error))
                {
                    return false;
                }
            }
            else if (!DurationRules.TryAcceptGuest(DurationMode, FixedCatalogMinutes(), MinimumMinutes, MaximumMinutes, StepMinutes, durationMinutes, out var accepted, out error) || accepted != durationMinutes)
            {
                error = string.IsNullOrEmpty(error) ? "Duration is not on the guest grid." : error;
                return false;
            }
        }

        if (!staffOverride && !PolicyWindow.OnGrid(start, TimeZoneId, SlotGridMinutes, out error))
        {
            return false;
        }

        if (!PolicyWindow.IsBookable(now, start, MinimumNoticeMinutes, MaximumAdvanceDays))
        {
            error = "That time is outside the booking window.";
            return false;
        }

        if (amountMinor < 0)
        {
            error = "Price must be a non-negative number of minor units.";
            return false;
        }

        var changedQuote = durationMinutes != DurationMinutes || amountMinor != AmountMinor;
        if (changedQuote && (!staffOverride || string.IsNullOrWhiteSpace(reason)))
        {
            error = staffOverride
                ? "A reason is required to override the duration or price."
                : "Guests cannot override the duration or price.";
            return false;
        }

        var visitEnd = start.AddMinutes(durationMinutes);
        var blockedStart = start.AddMinutes(-BufferBeforeMinutes);
        var blockedEnd = visitEnd.AddMinutes(BufferAfterMinutes);
        if (start >= visitEnd || blockedStart >= blockedEnd || blockedStart > start || blockedEnd < visitEnd)
        {
            error = "The blocked range must cover the visit.";
            return false;
        }

        var previousStart = VisitStart;
        var previousEnd = VisitEnd;
        VisitStart = start;
        VisitEnd = visitEnd;
        BlockedStart = blockedStart;
        BlockedEnd = blockedEnd;
        DurationMinutes = durationMinutes;
        AmountMinor = amountMinor;
        if (changedQuote)
        {
            OverrideActorId = actorId;
            OverrideReason = reason!.Trim();
        }

        AddChange(now, channel, actorId, staffOverride ? "rescheduled" : "rescheduled", previousStart, previousEnd);
        error = string.Empty;
        return true;
    }

    public bool TryMark(AppointmentStatus status, DateTimeOffset now, Guid actorId, out string error)
    {
        if (!StatusTransitions.TryChange(Status, status, staff: true, out error))
        {
            return false;
        }

        if (actorId == Guid.Empty)
        {
            error = "An actor is required.";
            return false;
        }

        Status = status;
        AddChange(now, BookingChannel.Staff, actorId, AppointmentStatusNames.ToName(status), previousStart: null, previousEnd: null);
        error = string.Empty;
        return true;
    }

    internal void PrepareForEmployee(Guid employeeId, string employeeName)
    {
        if (Persisted)
        {
            throw new InvalidOperationException("The appointment is already stored.");
        }

        if (employeeId == Guid.Empty || string.IsNullOrWhiteSpace(employeeName))
        {
            throw new ArgumentException("Employee is required.");
        }

        EmployeeId = employeeId;
        EmployeeName = employeeName.Trim();
        _uncommitted.Clear();
        AddChange(CreatedAt, Channel, OverrideActorId, "booked", previousStart: null, previousEnd: null);
    }

    internal void MarkPersisted()
    {
        Persisted = true;
        _uncommitted.Clear();
    }

    internal static AppointmentBooking Rehydrate(
        Guid id,
        Guid businessId,
        Guid employeeId,
        string employeeName,
        Guid serviceId,
        string serviceName,
        AppointmentStatus status,
        string customerName,
        string customerEmail,
        string? customerPhone,
        DateTimeOffset visitStart,
        DateTimeOffset visitEnd,
        DateTimeOffset blockedStart,
        DateTimeOffset blockedEnd,
        string durationMode,
        int durationMinutes,
        int? catalogDurationMinutes,
        int? minimumMinutes,
        int? maximumMinutes,
        int? stepMinutes,
        int bufferBeforeMinutes,
        int bufferAfterMinutes,
        string priceMode,
        int amountMinor,
        string currency,
        int cancelCutoffHours,
        int rescheduleCutoffHours,
        int minimumNoticeMinutes,
        int maximumAdvanceDays,
        int slotGridMinutes,
        string timeZoneId,
        BookingChannel channel,
        Guid? overrideActorId,
        string? overrideReason,
        byte[] tokenHash,
        DateTimeOffset createdAt,
        string businessName,
        string? businessContactEmail,
        int reminderLeadMinutes) =>
        new()
        {
            Id = id,
            BusinessId = businessId,
            EmployeeId = employeeId,
            EmployeeName = employeeName,
            ServiceId = serviceId,
            ServiceName = serviceName,
            Status = status,
            CustomerName = customerName,
            CustomerEmail = customerEmail,
            CustomerPhone = customerPhone,
            VisitStart = visitStart,
            VisitEnd = visitEnd,
            BlockedStart = blockedStart,
            BlockedEnd = blockedEnd,
            DurationMode = durationMode,
            DurationMinutes = durationMinutes,
            CatalogDurationMinutes = catalogDurationMinutes,
            MinimumMinutes = minimumMinutes,
            MaximumMinutes = maximumMinutes,
            StepMinutes = stepMinutes,
            BufferBeforeMinutes = bufferBeforeMinutes,
            BufferAfterMinutes = bufferAfterMinutes,
            PriceMode = priceMode,
            AmountMinor = amountMinor,
            Currency = currency,
            CancelCutoffHours = cancelCutoffHours,
            RescheduleCutoffHours = rescheduleCutoffHours,
            MinimumNoticeMinutes = minimumNoticeMinutes,
            MaximumAdvanceDays = maximumAdvanceDays,
            SlotGridMinutes = slotGridMinutes,
            TimeZoneId = timeZoneId,
            BusinessName = businessName,
            BusinessContactEmail = businessContactEmail,
            ReminderLeadMinutes = reminderLeadMinutes > 0 ? reminderLeadMinutes : DefaultReminderLeadMinutes,
            Channel = channel,
            OverrideActorId = overrideActorId,
            OverrideReason = overrideReason,
            TokenHash = tokenHash,
            CreatedAt = createdAt,
            Persisted = true,
        };

    private int? FixedCatalogMinutes() =>
        string.Equals(DurationMode, "Fixed", StringComparison.OrdinalIgnoreCase)
            ? CatalogDurationMinutes ?? DurationMinutes
            : null;

    private void AddChange(DateTimeOffset now, BookingChannel channel, Guid? actorId, string? reason, DateTimeOffset? previousStart, DateTimeOffset? previousEnd)
    {
        _uncommitted.Add(new AppointmentChange(
            Guid.NewGuid(),
            Status,
            VisitStart,
            VisitEnd,
            previousStart,
            previousEnd,
            now,
            channel,
            actorId,
            reason));
    }

    private static bool EncodingEquals(byte[] hash, string rawToken)
    {
        var raw = System.Text.Encoding.UTF8.GetBytes(rawToken);
        return raw.Length == hash.Length && CryptographicOperations.FixedTimeEquals(raw, hash);
    }
}
