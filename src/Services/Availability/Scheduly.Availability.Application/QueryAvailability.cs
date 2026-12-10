using Scheduly.Availability.Domain;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Availability.Application;

public sealed class QueryAvailability(
    IBusinessSchedules businesses,
    IServiceCatalog services,
    IEmployeeCalendars employees,
    IBlockedRanges blockedRanges,
    TimeProvider time)
{
    public async Task<Result<AvailabilityView>> ExecuteAsync(AvailabilityQuery query, CancellationToken cancellationToken)
    {
        if (query.BusinessId == Guid.Empty)
        {
            return Result<AvailabilityView>.Fail(FailureCodes.Validation, "A business is required.");
        }

        if (query.ServiceId == Guid.Empty)
        {
            return Result<AvailabilityView>.Fail(FailureCodes.Validation, "A service is required.");
        }

        if (query.Date == default)
        {
            return Result<AvailabilityView>.Fail(FailureCodes.Validation, "A date is required.");
        }

        var business = await businesses.GetAsync(query.BusinessId, cancellationToken);
        if (!business.IsSuccess || business.Value is null)
        {
            return Result<AvailabilityView>.Fail(business.Failure!.Code, business.Failure.Detail);
        }

        if (!business.Value.AcceptsBookings)
        {
            return Result<AvailabilityView>.Success(Empty(query.Date, business.Value.TimeZoneId, 0));
        }

        var service = await services.GetAsync(query.BusinessId, query.ServiceId, cancellationToken);
        if (!service.IsSuccess || service.Value is null)
        {
            return Result<AvailabilityView>.Fail(service.Failure!.Code, service.Failure.Detail);
        }

        if (!service.Value.Active)
        {
            return Result<AvailabilityView>.Success(Empty(query.Date, business.Value.TimeZoneId, 0));
        }

        if (!DurationSelection.TrySelect(service.Value, query.DurationMinutes, out var duration, out var durationError))
        {
            return Result<AvailabilityView>.Fail(FailureCodes.Validation, durationError);
        }

        if (!LocalClock.TryGetZone(business.Value.TimeZoneId, out var zone))
        {
            return Result<AvailabilityView>.Fail(FailureCodes.Validation, "Time zone is not recognized.");
        }

        var employeeIds = query.EmployeeId is Guid requested
            ? service.Value.EmployeeIds.Where(id => id == requested).ToArray()
            : service.Value.EmployeeIds.Distinct().ToArray();
        if (employeeIds.Length == 0)
        {
            return Result<AvailabilityView>.Success(Empty(query.Date, business.Value.TimeZoneId, duration));
        }

        var dayStart = LocalClock.Resolve(query.Date, TimeOnly.MinValue, zone);
        var dayEnd = LocalClock.Resolve(query.Date.AddDays(1), TimeOnly.MinValue, zone);
        if (dayStart.Count == 0 || dayEnd.Count == 0)
        {
            return Result<AvailabilityView>.Fail(FailureCodes.Validation, "Time zone is not recognized.");
        }

        var from = dayStart[0].AddMinutes(-service.Value.BufferBeforeMinutes);
        var to = dayEnd[0].AddMinutes(service.Value.BufferAfterMinutes);
        var days = new List<EmployeeDay>();
        foreach (var employeeId in employeeIds)
        {
            var calendar = await employees.GetAsync(query.BusinessId, employeeId, from, to, cancellationToken);
            if (!calendar.IsSuccess || calendar.Value is null)
            {
                if (calendar.Failure?.Code == FailureCodes.NotFound)
                {
                    continue;
                }

                return Result<AvailabilityView>.Fail(calendar.Failure!.Code, calendar.Failure.Detail);
            }

            var blocks = await blockedRanges.GetAsync(query.BusinessId, employeeId, from, to, cancellationToken);
            if (!blocks.IsSuccess || blocks.Value is null)
            {
                return Result<AvailabilityView>.Fail(blocks.Failure!.Code, blocks.Failure.Detail);
            }

            days.Add(new EmployeeDay(
                calendar.Value.EmployeeId,
                calendar.Value.Active,
                Assigned: true,
                calendar.Value.WeeklyHours,
                calendar.Value.Breaks,
                calendar.Value.Holidays,
                calendar.Value.TimeOff,
                blocks.Value));
        }

        var slots = SlotCalculator.Calculate(
            query.Date,
            time.GetUtcNow(),
            business.Value,
            serviceActive: true,
            duration,
            service.Value.BufferBeforeMinutes,
            service.Value.BufferAfterMinutes,
            days);

        return Result<AvailabilityView>.Success(new AvailabilityView(
            query.Date,
            business.Value.TimeZoneId,
            duration,
            slots.Select(slot => new SlotView(
                slot.Start,
                slot.End,
                slot.EmployeeIds[0],
                slot.EmployeeIds,
                slot.LocalStart,
                slot.DurationMinutes)).ToArray()));
    }

    private static AvailabilityView Empty(DateOnly date, string timeZoneId, int durationMinutes) =>
        new(date, timeZoneId, durationMinutes, []);
}
