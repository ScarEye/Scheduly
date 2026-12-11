using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Scheduly.Availability.Application;
using Scheduly.Availability.Domain;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Availability.Infrastructure;

public interface IInternalTokens
{
    Task<string> GetAsync(string scope, CancellationToken cancellationToken);
}

public static class InternalScopes
{
    public const string Business = "business.profile.read";
    public const string Catalog = "catalog.services.read";
    public const string Employee = "employee.directory.read";
    public const string Appointment = "appointment.blocks.read";
}

public sealed class BusinessScheduleClient(HttpClient http, IInternalTokens tokens) : IBusinessSchedules
{
    public async Task<Result<BusinessDay>> GetAsync(Guid businessId, CancellationToken cancellationToken)
    {
        var result = await Downstream.GetAsync<BookingPayload>(
            http,
            tokens,
            InternalScopes.Business,
            $"internal/businesses/{businessId}/booking-context",
            "Business was not found.",
            "Business schedule could not be loaded.",
            missingIsNotFound: true,
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Result<BusinessDay>.Fail(result.Failure!.Code, result.Failure.Detail);
        }

        if (!TryHours(result.Value.Hours, out var hours))
        {
            return Result<BusinessDay>.Fail(FailureCodes.Dependency, "Business schedule could not be loaded.");
        }

        return Result<BusinessDay>.Success(new BusinessDay(
            result.Value.TimeZoneId,
            result.Value.AcceptsBookings,
            result.Value.Policy.MinimumNoticeMinutes,
            result.Value.Policy.MaximumAdvanceDays,
            result.Value.Policy.SlotGridMinutes,
            hours));
    }

    private static bool TryHours(IReadOnlyList<HoursPayload>? rows, out IReadOnlyList<LocalHours> hours)
    {
        var mapped = new List<LocalHours>();
        foreach (var row in rows ?? [])
        {
            if (!Enum.TryParse<DayOfWeek>(row.Day, ignoreCase: true, out var day)
                || !TimeOnly.TryParseExact(row.Open, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var open)
                || !TimeOnly.TryParseExact(row.Close, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var close))
            {
                hours = [];
                return false;
            }

            mapped.Add(new LocalHours(day, open, close));
        }

        hours = mapped;
        return true;
    }

    private sealed record BookingPayload(string TimeZoneId, bool AcceptsBookings, PolicyPayload Policy, IReadOnlyList<HoursPayload> Hours);

    private sealed record PolicyPayload(int MinimumNoticeMinutes, int MaximumAdvanceDays, int SlotGridMinutes);

    private sealed record HoursPayload(string Day, string Open, string Close);
}

public sealed class ServiceCatalogClient(HttpClient http, IInternalTokens tokens) : IServiceCatalog
{
    public async Task<Result<ServiceDefinition>> GetAsync(Guid businessId, Guid serviceId, CancellationToken cancellationToken)
    {
        var result = await Downstream.GetAsync<ServicePayload>(
            http,
            tokens,
            InternalScopes.Catalog,
            $"internal/businesses/{businessId}/services/{serviceId}",
            "Service was not found.",
            "Service timing could not be loaded.",
            missingIsNotFound: true,
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Result<ServiceDefinition>.Fail(result.Failure!.Code, result.Failure.Detail);
        }

        var flexible = string.Equals(result.Value.DurationMode, "Flexible", StringComparison.OrdinalIgnoreCase);
        var fixedMode = string.Equals(result.Value.DurationMode, "Fixed", StringComparison.OrdinalIgnoreCase);
        if (!flexible && !fixedMode)
        {
            return Result<ServiceDefinition>.Fail(FailureCodes.Dependency, "Service timing could not be loaded.");
        }

        return Result<ServiceDefinition>.Success(new ServiceDefinition(
            result.Value.Active,
            flexible,
            result.Value.DurationMinutes,
            result.Value.MinMinutes,
            result.Value.MaxMinutes,
            result.Value.StepMinutes,
            result.Value.BufferBeforeMinutes,
            result.Value.BufferAfterMinutes,
            result.Value.EmployeeIds ?? []));
    }

    private sealed record ServicePayload(
        bool Active,
        string DurationMode,
        int? DurationMinutes,
        int? MinMinutes,
        int? MaxMinutes,
        int? StepMinutes,
        int BufferBeforeMinutes,
        int BufferAfterMinutes,
        IReadOnlyList<Guid>? EmployeeIds);
}

public sealed class EmployeeCalendarClient(HttpClient http, IInternalTokens tokens) : IEmployeeCalendars
{
    public async Task<Result<EmployeeCalendar>> GetAsync(
        Guid businessId,
        Guid employeeId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var path = $"internal/businesses/{businessId}/employees/{employeeId}/calendar?from={Escape(from)}&to={Escape(to)}";
        var result = await Downstream.GetAsync<CalendarPayload>(
            http,
            tokens,
            InternalScopes.Employee,
            path,
            "Employee was not found.",
            "Employee schedule could not be loaded.",
            missingIsNotFound: true,
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Result<EmployeeCalendar>.Fail(result.Failure!.Code, result.Failure.Detail);
        }

        if (!TryIntervals(result.Value.WeeklyHours, out var hours) || !TryIntervals(result.Value.Breaks, out var breaks))
        {
            return Result<EmployeeCalendar>.Fail(FailureCodes.Dependency, "Employee schedule could not be loaded.");
        }

        var timeOff = (result.Value.TimeOff ?? [])
            .Select(item => new TimeRange(item.StartsAt, item.EndsAt))
            .ToArray();
        var holidays = (result.Value.Holidays ?? []).Select(item => item.Date).ToArray();
        return Result<EmployeeCalendar>.Success(new EmployeeCalendar(
            result.Value.EmployeeId,
            result.Value.Active,
            hours,
            breaks,
            holidays,
            timeOff));
    }

    private static bool TryIntervals(IReadOnlyList<IntervalPayload>? rows, out IReadOnlyList<LocalHours> hours)
    {
        var mapped = new List<LocalHours>();
        foreach (var row in rows ?? [])
        {
            if (!Enum.TryParse<DayOfWeek>(row.Day, ignoreCase: true, out var day)
                || !TimeOnly.TryParseExact(row.StartsAt, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var start)
                || !TimeOnly.TryParseExact(row.EndsAt, "HH:mm:ss", CultureInfo.InvariantCulture, DateTimeStyles.None, out var end))
            {
                hours = [];
                return false;
            }

            mapped.Add(new LocalHours(day, start, end));
        }

        hours = mapped;
        return true;
    }

    private static string Escape(DateTimeOffset value) =>
        Uri.EscapeDataString(value.ToString("o", CultureInfo.InvariantCulture));

    private sealed record CalendarPayload(
        Guid EmployeeId,
        bool Active,
        IReadOnlyList<IntervalPayload>? WeeklyHours,
        IReadOnlyList<IntervalPayload>? Breaks,
        IReadOnlyList<HolidayPayload>? Holidays,
        IReadOnlyList<TimeOffPayload>? TimeOff);

    private sealed record IntervalPayload(string Day, string StartsAt, string EndsAt);

    private sealed record HolidayPayload(DateOnly Date);

    private sealed record TimeOffPayload(DateTimeOffset StartsAt, DateTimeOffset EndsAt);
}

public sealed class BlockedRangeClient(HttpClient http, IInternalTokens tokens) : IBlockedRanges
{
    public async Task<Result<IReadOnlyList<TimeRange>>> GetAsync(
        Guid businessId,
        Guid employeeId,
        DateTimeOffset from,
        DateTimeOffset to,
        CancellationToken cancellationToken)
    {
        var path = $"internal/businesses/{businessId}/employees/{employeeId}/blocked-ranges?from={Uri.EscapeDataString(from.ToString("o", CultureInfo.InvariantCulture))}&to={Uri.EscapeDataString(to.ToString("o", CultureInfo.InvariantCulture))}";
        var result = await Downstream.GetAsync<List<BlockPayload>>(
            http,
            tokens,
            InternalScopes.Appointment,
            path,
            "Blocked ranges could not be loaded.",
            "Blocked ranges could not be loaded.",
            missingIsNotFound: false,
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Result<IReadOnlyList<TimeRange>>.Fail(result.Failure!.Code, result.Failure.Detail);
        }

        return Result<IReadOnlyList<TimeRange>>.Success(result.Value.Select(item => new TimeRange(item.Start, item.End)).ToArray());
    }

    private sealed record BlockPayload(DateTimeOffset Start, DateTimeOffset End);
}

public readonly record struct BlockSeed(Guid AppointmentId, DateTimeOffset Start, DateTimeOffset End);

public interface IBlockHistory
{
    Task<Result<IReadOnlyList<BlockSeed>>> ListAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken);
}

public sealed class AppointmentBlockHistory(HttpClient http, IInternalTokens tokens) : IBlockHistory
{
    public async Task<Result<IReadOnlyList<BlockSeed>>> ListAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        var result = await Downstream.GetAsync<List<SnapshotPayload>>(
            http,
            tokens,
            InternalScopes.Appointment,
            $"internal/businesses/{businessId}/employees/{employeeId}/blocked-ranges/snapshot",
            "Blocked ranges could not be loaded.",
            "Blocked ranges could not be loaded.",
            missingIsNotFound: false,
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Result<IReadOnlyList<BlockSeed>>.Fail(result.Failure!.Code, result.Failure.Detail);
        }

        return Result<IReadOnlyList<BlockSeed>>.Success(
            result.Value.Select(item => new BlockSeed(item.AppointmentId, item.Start, item.End)).ToArray());
    }

    private sealed record SnapshotPayload(Guid AppointmentId, DateTimeOffset Start, DateTimeOffset End);
}

internal static class Downstream
{
    public static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public static async Task<Result<T>> GetAsync<T>(
        HttpClient http,
        IInternalTokens tokens,
        string scope,
        string relativeUrl,
        string notFoundDetail,
        string dependencyDetail,
        bool missingIsNotFound,
        CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            var token = await tokens.GetAsync(scope, cancellationToken);
            using var request = new HttpRequestMessage(HttpMethod.Get, relativeUrl);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await http.SendAsync(request, cancellationToken);
            if (missingIsNotFound && response.StatusCode == HttpStatusCode.NotFound)
            {
                return Result<T>.Fail(FailureCodes.NotFound, notFoundDetail);
            }

            if (!response.IsSuccessStatusCode)
            {
                return Result<T>.Fail(FailureCodes.Dependency, dependencyDetail);
            }

            var payload = await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
            return payload is null
                ? Result<T>.Fail(FailureCodes.Dependency, dependencyDetail)
                : Result<T>.Success(payload);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException)
        {
            return Result<T>.Fail(FailureCodes.Dependency, dependencyDetail);
        }
    }
}
