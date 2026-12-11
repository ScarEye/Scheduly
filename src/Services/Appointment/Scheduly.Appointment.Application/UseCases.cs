using FluentValidation;
using Scheduly.Appointment.Domain;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Appointment.Application;

public sealed class CreateAppointmentCommandValidator : AbstractValidator<CreateAppointmentCommand>
{
    public CreateAppointmentCommandValidator()
    {
        RuleFor(command => command.BusinessId).NotEmpty();
        RuleFor(command => command.ServiceId).NotEmpty();
        RuleFor(command => command.Start).NotEqual(default(DateTimeOffset));
        RuleFor(command => command.CustomerName).NotEmpty().MaximumLength(120);
        RuleFor(command => command.CustomerEmail).NotEmpty().EmailAddress().MaximumLength(200);
        RuleFor(command => command.CustomerPhone).MaximumLength(40);
        RuleFor(command => command.IdempotencyKey).NotEmpty().MaximumLength(200);
        RuleFor(command => command.PayloadFingerprint).NotEmpty();
        RuleFor(command => command.OverrideReason).MaximumLength(500);
        RuleFor(command => command.PriceAmountMinor).GreaterThanOrEqualTo(0).When(command => command.PriceAmountMinor is not null);
        RuleFor(command => command.DurationMinutes).GreaterThan(0).When(command => command.DurationMinutes is not null);
    }
}

public sealed class CreateAppointment(
    IValidator<CreateAppointmentCommand> validator,
    IBookingFacts facts,
    IAppointmentRepository appointments,
    TimeProvider time)
{
    public async Task<Result<AppointmentView>> ExecuteAsync(CreateAppointmentCommand command, CancellationToken cancellationToken)
    {
        var validation = await validator.ValidateAsync(command, cancellationToken);
        if (!validation.IsValid)
        {
            return Result<AppointmentView>.Fail(FailureCodes.Validation, string.Join(' ', validation.Errors.Select(error => error.ErrorMessage)));
        }

        var businessResult = await facts.GetBusinessAsync(command.BusinessId, cancellationToken);
        if (!businessResult.IsSuccess || businessResult.Value is not BusinessSnapshot business)
        {
            return Result<AppointmentView>.Fail(businessResult.Failure!.Code, businessResult.Failure.Detail);
        }

        if (!business.AcceptsBookings)
        {
            var detail = string.Equals(business.Status, "Suspended", StringComparison.OrdinalIgnoreCase)
                ? "This business is suspended."
                : "This business is not accepting bookings.";
            return Result<AppointmentView>.Fail(FailureCodes.Forbidden, detail);
        }

        var serviceResult = await facts.GetServiceAsync(command.BusinessId, command.ServiceId, cancellationToken);
        if (!serviceResult.IsSuccess || serviceResult.Value is not ServiceSnapshot service)
        {
            return Result<AppointmentView>.Fail(serviceResult.Failure!.Code, serviceResult.Failure.Detail);
        }

        if (!service.Active)
        {
            return Result<AppointmentView>.Fail(FailureCodes.Conflict, "Service is not available.");
        }

        var guestDuration = DurationRules.TryAcceptGuest(
            service.DurationMode,
            service.DurationMinutes,
            service.MinimumMinutes,
            service.MaximumMinutes,
            service.StepMinutes,
            command.DurationMinutes,
            out var duration,
            out var durationError);
        var staffOverride = false;
        if (!guestDuration)
        {
            if (!command.Staff || command.DurationMinutes is not int requested || !DurationRules.TryAcceptStaff(requested, out _))
            {
                return Result<AppointmentView>.Fail(FailureCodes.Validation, durationError);
            }

            if (string.IsNullOrWhiteSpace(command.OverrideReason))
            {
                return Result<AppointmentView>.Fail(FailureCodes.Validation, "A reason is required to override the duration.");
            }

            duration = requested;
            staffOverride = true;
        }

        var quoted = PriceQuote.TryCalculate(
            service.PriceMode,
            service.AmountMinor,
            service.DurationMode,
            duration,
            service.MinimumMinutes,
            service.StepMinutes,
            out var price,
            out var priceError);
        if (!quoted)
        {
            if (command.Staff && command.PriceAmountMinor is int overridePrice && !string.IsNullOrWhiteSpace(command.OverrideReason))
            {
                price = overridePrice;
                staffOverride = true;
            }
            else
            {
                return Result<AppointmentView>.Fail(FailureCodes.Validation, priceError);
            }
        }
        else if (command.PriceAmountMinor is int custom && custom != price)
        {
            if (!command.Staff || string.IsNullOrWhiteSpace(command.OverrideReason))
            {
                return Result<AppointmentView>.Fail(FailureCodes.Validation, "A reason is required to override the price.");
            }

            price = custom;
            staffOverride = true;
        }

        if (!command.Staff && (command.PriceAmountMinor is not null && command.PriceAmountMinor != price || !string.IsNullOrWhiteSpace(command.OverrideReason)))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Validation, "Guests cannot override the duration or price.");
        }

        if (!staffOverride && !PolicyWindow.OnGrid(command.Start, business.TimeZoneId, business.SlotGridMinutes, out var gridError))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Validation, gridError);
        }

        var now = time.GetUtcNow();
        if (!PolicyWindow.IsBookable(now, command.Start, business.MinimumNoticeMinutes, business.MaximumAdvanceDays))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Validation, "That time is outside the booking window.");
        }

        var candidatesResult = await ResolveCandidatesAsync(command, service, business, duration, cancellationToken);
        if (!candidatesResult.IsSuccess || candidatesResult.Value is not CandidateSet candidates)
        {
            return Result<AppointmentView>.Fail(candidatesResult.Failure!.Code, candidatesResult.Failure.Detail);
        }

        var first = candidates.Ids[0];
        if (!AppointmentBooking.TryCreate(
                command.BusinessId,
                first,
                candidates.Names[first],
                service.ServiceId,
                service.Name,
                service.DurationMode,
                duration,
                string.Equals(service.DurationMode, "Fixed", StringComparison.OrdinalIgnoreCase) ? service.DurationMinutes : null,
                service.MinimumMinutes,
                service.MaximumMinutes,
                service.StepMinutes,
                service.BufferBeforeMinutes,
                service.BufferAfterMinutes,
                service.PriceMode,
                price,
                service.Currency,
                business.CancelCutoffHours,
                business.RescheduleCutoffHours,
                business.MinimumNoticeMinutes,
                business.MaximumAdvanceDays,
                business.SlotGridMinutes,
                business.TimeZoneId,
                command.Staff ? BookingChannel.Staff : BookingChannel.Guest,
                staffOverride ? command.ActorUserId : null,
                staffOverride ? command.OverrideReason : null,
                command.CustomerName,
                command.CustomerEmail,
                command.CustomerPhone,
                command.Start,
                now,
                out var booking,
                out var rawToken,
                out var createError) || booking is null)
        {
            return Result<AppointmentView>.Fail(FailureCodes.Validation, createError);
        }

        booking.RememberNotice(business.Name, business.ContactEmail, business.ReminderLeadMinutes);
        return await appointments.CreateAsync(
            booking,
            candidates.Ids,
            candidates.Names,
            command.IdempotencyKey.Trim(),
            command.PayloadFingerprint,
            rawToken,
            cancellationToken);
    }

    private async Task<Result<CandidateSet>> ResolveCandidatesAsync(
        CreateAppointmentCommand command,
        ServiceSnapshot service,
        BusinessSnapshot business,
        int duration,
        CancellationToken cancellationToken)
    {
        if (command.EmployeeId is Guid chosen)
        {
            if (!service.EmployeeIds.Contains(chosen))
            {
                return Result<CandidateSet>.Fail(FailureCodes.Validation, "Employee is not assigned to this service.");
            }

            var employeeResult = await facts.GetEmployeeAsync(command.BusinessId, chosen, cancellationToken);
            if (!employeeResult.IsSuccess || employeeResult.Value is not EmployeeSnapshot employee)
            {
                return Result<CandidateSet>.Fail(employeeResult.Failure!.Code, employeeResult.Failure.Detail);
            }

            if (!employee.Active)
            {
                return Result<CandidateSet>.Fail(FailureCodes.Conflict, "Employee is not available.");
            }

            if (command.Staff && !command.ActorIsOwner)
            {
                var self = await OwnEmployeeAsync(command, cancellationToken);
                if (!self.IsSuccess || self.Value != chosen)
                {
                    return Result<CandidateSet>.Fail(self.Failure?.Code ?? FailureCodes.Forbidden, self.Failure?.Detail ?? "You can only book your own appointments.");
                }
            }

            return Result<CandidateSet>.Success(new CandidateSet([chosen], new Dictionary<Guid, string> { [chosen] = employee.Name }));
        }

        if (command.Staff && !command.ActorIsOwner)
        {
            return Result<CandidateSet>.Fail(FailureCodes.Forbidden, "Choose an employee.");
        }

        if (!PolicyWindow.TryLocalDate(command.Start, business.TimeZoneId, out var date, out var zoneError))
        {
            return Result<CandidateSet>.Fail(FailureCodes.Validation, zoneError);
        }

        var listed = await facts.CandidateEmployeesAsync(command.BusinessId, service.ServiceId, date, duration, command.Start, cancellationToken);
        if (!listed.IsSuccess || listed.Value is null)
        {
            return Result<CandidateSet>.Fail(listed.Failure!.Code, listed.Failure.Detail);
        }

        var directory = await facts.ListEmployeesAsync(command.BusinessId, cancellationToken);
        if (!directory.IsSuccess || directory.Value is null)
        {
            return Result<CandidateSet>.Fail(directory.Failure!.Code, directory.Failure.Detail);
        }

        var names = directory.Value.Where(employee => employee.Active).ToDictionary(employee => employee.EmployeeId, employee => employee.Name);
        var ids = listed.Value.Where(id => service.EmployeeIds.Contains(id) && names.ContainsKey(id)).Distinct().ToArray();
        if (ids.Length == 0)
        {
            return Result<CandidateSet>.Fail(FailureCodes.Conflict, "That time is no longer available.");
        }

        return Result<CandidateSet>.Success(new CandidateSet(ids, names));
    }

    private async Task<Result<Guid>> OwnEmployeeAsync(CreateAppointmentCommand command, CancellationToken cancellationToken)
    {
        var directory = await facts.ListEmployeesAsync(command.BusinessId, cancellationToken);
        if (!directory.IsSuccess || directory.Value is null)
        {
            return Result<Guid>.Fail(directory.Failure!.Code, directory.Failure.Detail);
        }

        var self = directory.Value.FirstOrDefault(employee => employee.IdentityUserId == command.ActorUserId && employee.Active);
        return self is null
            ? Result<Guid>.Fail(FailureCodes.Forbidden, "You can only book your own appointments.")
            : Result<Guid>.Success(self.EmployeeId);
    }

    private sealed record CandidateSet(IReadOnlyList<Guid> Ids, IReadOnlyDictionary<Guid, string> Names);
}

public sealed class ListAppointments(IBookingFacts facts, IAppointmentRepository appointments)
{
    public async Task<Result<IReadOnlyList<AppointmentView>>> ExecuteAsync(ListAppointmentsQuery query, CancellationToken cancellationToken)
    {
        var business = await facts.GetBusinessAsync(query.BusinessId, cancellationToken);
        if (!business.IsSuccess || business.Value is null)
        {
            return Result<IReadOnlyList<AppointmentView>>.Fail(business.Failure!.Code, business.Failure.Detail);
        }

        DateTimeOffset from;
        DateTimeOffset to;
        if (query.From is DateTimeOffset start && query.To is DateTimeOffset end)
        {
            if (start >= end)
            {
                return Result<IReadOnlyList<AppointmentView>>.Fail(FailureCodes.Validation, "The end of the range must be after the start.");
            }

            from = start;
            to = end;
        }
        else if (query.Date is DateOnly date && !string.IsNullOrWhiteSpace(query.View))
        {
            if (!PolicyWindow.TryView(query.View, date, business.Value.TimeZoneId, out from, out to, out var error))
            {
                return Result<IReadOnlyList<AppointmentView>>.Fail(FailureCodes.Validation, error);
            }
        }
        else
        {
            return Result<IReadOnlyList<AppointmentView>>.Fail(FailureCodes.Validation, "Provide a from/to range or a day, week, or month view.");
        }

        Guid? employeeId = query.EmployeeId;
        if (!query.ActorIsOwner)
        {
            var directory = await facts.ListEmployeesAsync(query.BusinessId, cancellationToken);
            if (!directory.IsSuccess || directory.Value is null)
            {
                return Result<IReadOnlyList<AppointmentView>>.Fail(directory.Failure!.Code, directory.Failure.Detail);
            }

            var self = directory.Value.FirstOrDefault(employee => employee.IdentityUserId == query.ActorUserId);
            if (self is null)
            {
                return Result<IReadOnlyList<AppointmentView>>.Fail(FailureCodes.Forbidden, "You can only view your own appointments.");
            }

            if (employeeId is Guid requested && requested != self.EmployeeId)
            {
                return Result<IReadOnlyList<AppointmentView>>.Fail(FailureCodes.Forbidden, "You can only view your own appointments.");
            }

            employeeId = self.EmployeeId;
        }

        var rows = await appointments.ListAsync(query.BusinessId, from, to, employeeId, query.ServiceId, cancellationToken);
        return Result<IReadOnlyList<AppointmentView>>.Success(rows.Select(row => AppointmentViews.From(row, null)).ToArray());
    }
}

public sealed class GetAppointment(IAppointmentRepository appointments)
{
    public async Task<Result<AppointmentView>> ExecuteAsync(Guid businessId, Guid appointmentId, CancellationToken cancellationToken)
    {
        var booking = await appointments.FindAsync(businessId, appointmentId, cancellationToken);
        return booking is null
            ? Result<AppointmentView>.Fail(FailureCodes.NotFound, "Appointment was not found.")
            : Result<AppointmentView>.Success(AppointmentViews.From(booking, null));
    }
}

public sealed class GetGuestAppointment(IAppointmentRepository appointments)
{
    public async Task<Result<AppointmentView>> ExecuteAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Validation, "A management token is required.");
        }

        var booking = await appointments.FindByTokenAsync(token, cancellationToken);
        return booking is null
            ? Result<AppointmentView>.Fail(FailureCodes.NotFound, "Appointment was not found.")
            : Result<AppointmentView>.Success(AppointmentViews.From(booking, null));
    }
}

public sealed class CancelAppointment(IAppointmentRepository appointments, TimeProvider time)
{
    public async Task<Result<AppointmentView>> ExecuteAsync(Guid businessId, Guid appointmentId, Guid actorId, CancellationToken cancellationToken)
    {
        var booking = await appointments.FindAsync(businessId, appointmentId, cancellationToken);
        if (booking is null)
        {
            return Result<AppointmentView>.Fail(FailureCodes.NotFound, "Appointment was not found.");
        }

        if (!booking.TryCancel(time.GetUtcNow(), BookingChannel.Staff, actorId, out var error))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Conflict, error);
        }

        var saved = await appointments.SaveAsync(booking, cancellationToken);
        return saved.IsSuccess
            ? Result<AppointmentView>.Success(AppointmentViews.From(booking, null))
            : Result<AppointmentView>.Fail(saved.Failure!.Code, saved.Failure.Detail);
    }
}

public sealed class CancelGuestAppointment(IAppointmentRepository appointments, TimeProvider time)
{
    public async Task<Result<AppointmentView>> ExecuteAsync(string? token, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Validation, "A management token is required.");
        }

        var booking = await appointments.FindByTokenAsync(token, cancellationToken);
        if (booking is null)
        {
            return Result<AppointmentView>.Fail(FailureCodes.NotFound, "Appointment was not found.");
        }

        if (!booking.TryCancel(time.GetUtcNow(), BookingChannel.Guest, null, out var error))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Conflict, error);
        }

        var saved = await appointments.SaveAsync(booking, cancellationToken);
        return saved.IsSuccess
            ? Result<AppointmentView>.Success(AppointmentViews.From(booking, null))
            : Result<AppointmentView>.Fail(saved.Failure!.Code, saved.Failure.Detail);
    }
}

public sealed class RescheduleAppointment(IAppointmentRepository appointments, TimeProvider time)
{
    public async Task<Result<AppointmentView>> ExecuteAsync(Guid businessId, Guid appointmentId, RescheduleCommand command, CancellationToken cancellationToken) =>
        await Reschedule(await appointments.FindAsync(businessId, appointmentId, cancellationToken), command, cancellationToken);

    public async Task<Result<AppointmentView>> ExecuteGuestAsync(string? token, RescheduleCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Validation, "A management token is required.");
        }

        return await Reschedule(await appointments.FindByTokenAsync(token, cancellationToken), command, cancellationToken);
    }

    private async Task<Result<AppointmentView>> Reschedule(AppointmentBooking? booking, RescheduleCommand command, CancellationToken cancellationToken)
    {
        if (booking is null)
        {
            return Result<AppointmentView>.Fail(FailureCodes.NotFound, "Appointment was not found.");
        }

        if (!command.Staff && (command.PriceAmountMinor is not null || !string.IsNullOrWhiteSpace(command.OverrideReason)))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Validation, "Guests cannot override the duration or price.");
        }

        var duration = command.DurationMinutes ?? booking.DurationMinutes;
        var price = command.PriceAmountMinor ?? booking.AmountMinor;
        var staffOverride = command.Staff && (duration != booking.DurationMinutes || price != booking.AmountMinor || !PolicyWindow.OnGrid(command.Start, booking.TimeZoneId, booking.SlotGridMinutes, out _));
        if (!booking.TryReschedule(
                command.Start,
                duration,
                price,
                staffOverride,
                command.OverrideReason,
                command.ActorUserId,
                time.GetUtcNow(),
                command.Staff ? BookingChannel.Staff : BookingChannel.Guest,
                out var error))
        {
            var code = error.Contains("window", StringComparison.OrdinalIgnoreCase) || error.Contains("confirmed", StringComparison.OrdinalIgnoreCase)
                ? FailureCodes.Conflict
                : FailureCodes.Validation;
            return Result<AppointmentView>.Fail(code, error);
        }

        var saved = await appointments.SaveAsync(booking, cancellationToken);
        return saved.IsSuccess
            ? Result<AppointmentView>.Success(AppointmentViews.From(booking, null))
            : Result<AppointmentView>.Fail(saved.Failure!.Code, saved.Failure.Detail);
    }
}

public sealed class ChangeAppointmentStatus(IAppointmentRepository appointments, TimeProvider time)
{
    public async Task<Result<AppointmentView>> ExecuteAsync(Guid businessId, Guid appointmentId, string? status, Guid actorId, CancellationToken cancellationToken)
    {
        if (!AppointmentStatusNames.TryParse(status, out var next) || next is not (AppointmentStatus.Completed or AppointmentStatus.NoShow or AppointmentStatus.Cancelled))
        {
            return Result<AppointmentView>.Fail(FailureCodes.Validation, "Status must be completed, no-show, or cancelled.");
        }

        var booking = await appointments.FindAsync(businessId, appointmentId, cancellationToken);
        if (booking is null)
        {
            return Result<AppointmentView>.Fail(FailureCodes.NotFound, "Appointment was not found.");
        }

        var changed = next == AppointmentStatus.Cancelled
            ? booking.TryCancel(time.GetUtcNow(), BookingChannel.Staff, actorId, out var error)
            : booking.TryMark(next, time.GetUtcNow(), actorId, out error);
        if (!changed)
        {
            return Result<AppointmentView>.Fail(FailureCodes.Conflict, error);
        }

        var saved = await appointments.SaveAsync(booking, cancellationToken);
        return saved.IsSuccess
            ? Result<AppointmentView>.Success(AppointmentViews.From(booking, null))
            : Result<AppointmentView>.Fail(saved.Failure!.Code, saved.Failure.Detail);
    }
}

public sealed class ListBlockedRanges(IAppointmentRepository appointments)
{
    public async Task<Result<IReadOnlyList<BlockedWindow>>> ExecuteAsync(
        Guid businessId,
        Guid employeeId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        if (businessId == Guid.Empty || employeeId == Guid.Empty || from >= to)
        {
            return Result<IReadOnlyList<BlockedWindow>>.Fail(FailureCodes.Validation, "A business, employee, and time range are required.");
        }

        var rows = await appointments.BlockedRangesAsync(businessId, employeeId, from, to, cancellationToken);
        return Result<IReadOnlyList<BlockedWindow>>.Success(rows);
    }

    public async Task<Result<IReadOnlyList<BlockSnapshot>>> SnapshotAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        if (businessId == Guid.Empty || employeeId == Guid.Empty)
        {
            return Result<IReadOnlyList<BlockSnapshot>>.Fail(FailureCodes.Validation, "A business and employee are required.");
        }

        var rows = await appointments.BlockSnapshotAsync(businessId, employeeId, cancellationToken);
        return Result<IReadOnlyList<BlockSnapshot>>.Success(rows);
    }
}
