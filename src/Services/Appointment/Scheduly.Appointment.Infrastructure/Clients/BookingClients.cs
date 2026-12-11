using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Configuration;
using Scheduly.Appointment.Application;
using Scheduly.BuildingBlocks.Application;

namespace Scheduly.Appointment.Infrastructure.Clients;

public interface IInternalTokens
{
    Task<string> GetAsync(string scope, CancellationToken cancellationToken);
}

public sealed class InternalTokens(IHttpClientFactory clients, IConfiguration configuration, TimeProvider time) : IInternalTokens
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly Dictionary<string, (string Token, DateTimeOffset Expires)> _cache = [];

    public async Task<string> GetAsync(string scope, CancellationToken cancellationToken)
    {
        if (_cache.TryGetValue(scope, out var cached) && time.GetUtcNow() < cached.Expires)
        {
            return cached.Token;
        }

        await _gate.WaitAsync(cancellationToken);
        try
        {
            if (_cache.TryGetValue(scope, out cached) && time.GetUtcNow() < cached.Expires)
            {
                return cached.Token;
            }

            var clientId = configuration["Identity:ClientId"] ?? "appointment";
            var secret = configuration["Identity:ClientSecret"];
            if (string.IsNullOrWhiteSpace(secret))
            {
                throw new InvalidOperationException("Identity:ClientSecret is required.");
            }

            var tokenClient = clients.CreateClient("identity");
            using var response = await tokenClient.PostAsJsonAsync(
                "internal/tokens",
                new { clientId, clientSecret = secret, scope },
                Json,
                cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new InvalidOperationException("Identity did not issue an internal token.");
            }

            var payload = await response.Content.ReadFromJsonAsync<TokenPayload>(Json, cancellationToken);
            if (payload is null || string.IsNullOrWhiteSpace(payload.AccessToken))
            {
                throw new InvalidOperationException("Identity did not issue an internal token.");
            }

            _cache[scope] = (payload.AccessToken, time.GetUtcNow().AddSeconds(Math.Max(30, payload.ExpiresIn - 30)));
            return payload.AccessToken;
        }
        finally
        {
            _gate.Release();
        }
    }

    private sealed record TokenPayload(string AccessToken, int ExpiresIn);
}

public sealed class HttpBookingFacts(IHttpClientFactory clients, IInternalTokens tokens) : IBookingFacts
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public async Task<Result<BusinessSnapshot>> GetBusinessAsync(Guid businessId, CancellationToken cancellationToken)
    {
        var result = await SendAsync<BusinessPayload>(
            "business",
            "business.profile.read",
            $"internal/businesses/{businessId:D}/booking-context",
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Result<BusinessSnapshot>.Fail(result.Failure!.Code, result.Failure.Detail);
        }

        var body = result.Value;
        if (body.Policy is null || string.IsNullOrWhiteSpace(body.TimeZoneId))
        {
            return Result<BusinessSnapshot>.Fail(FailureCodes.Dependency, "Booking details could not be loaded.");
        }

        return Result<BusinessSnapshot>.Success(new BusinessSnapshot(
            body.BusinessId,
            body.TimeZoneId,
            body.Status ?? string.Empty,
            body.AcceptsBookings,
            body.Policy.MinimumNoticeMinutes,
            body.Policy.MaximumAdvanceDays,
            body.Policy.SlotGridMinutes,
            body.Policy.CancelCutoffHours,
            body.Policy.RescheduleCutoffHours,
            body.Name ?? string.Empty,
            body.ContactEmail,
            body.Policy.ReminderLeadMinutes > 0 ? body.Policy.ReminderLeadMinutes : 1440));
    }

    public async Task<Result<ServiceSnapshot>> GetServiceAsync(Guid businessId, Guid serviceId, CancellationToken cancellationToken)
    {
        var result = await SendAsync<ServicePayload>(
            "catalog",
            "catalog.services.read",
            $"internal/businesses/{businessId:D}/services/{serviceId:D}",
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Result<ServiceSnapshot>.Fail(result.Failure!.Code, result.Failure.Detail);
        }

        var body = result.Value;
        return Result<ServiceSnapshot>.Success(new ServiceSnapshot(
            body.Id,
            body.Name ?? string.Empty,
            body.Active,
            body.DurationMode ?? string.Empty,
            body.DurationMinutes,
            body.MinMinutes,
            body.MaxMinutes,
            body.StepMinutes,
            body.BufferBeforeMinutes,
            body.BufferAfterMinutes,
            body.PriceMode ?? string.Empty,
            body.AmountMinor,
            body.Currency ?? string.Empty,
            body.EmployeeIds ?? []));
    }

    public async Task<Result<EmployeeSnapshot>> GetEmployeeAsync(Guid businessId, Guid employeeId, CancellationToken cancellationToken)
    {
        var result = await SendAsync<EmployeePayload>(
            "employee",
            "employee.directory.read",
            $"internal/businesses/{businessId:D}/employees/{employeeId:D}",
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Result<EmployeeSnapshot>.Fail(result.Failure!.Code, result.Failure.Detail);
        }

        return Result<EmployeeSnapshot>.Success(ToEmployee(result.Value));
    }

    public async Task<Result<IReadOnlyList<EmployeeSnapshot>>> ListEmployeesAsync(Guid businessId, CancellationToken cancellationToken)
    {
        var result = await SendAsync<List<EmployeePayload>>(
            "employee",
            "employee.directory.read",
            $"internal/businesses/{businessId:D}/employees",
            cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Result<IReadOnlyList<EmployeeSnapshot>>.Fail(result.Failure!.Code, result.Failure.Detail);
        }

        return Result<IReadOnlyList<EmployeeSnapshot>>.Success(result.Value.Select(ToEmployee).ToArray());
    }

    public async Task<Result<IReadOnlyList<Guid>>> CandidateEmployeesAsync(
        Guid businessId,
        Guid serviceId,
        DateOnly date,
        int durationMinutes,
        DateTimeOffset start,
        CancellationToken cancellationToken)
    {
        var path = $"internal/businesses/{businessId:D}/availability?serviceId={serviceId:D}&date={date:yyyy-MM-dd}&durationMinutes={durationMinutes}";
        var result = await SendAsync<AvailabilityPayload>("availability", "availability.slots.read", path, cancellationToken);
        if (!result.IsSuccess || result.Value is null)
        {
            return Result<IReadOnlyList<Guid>>.Fail(result.Failure!.Code, result.Failure.Detail);
        }

        var slot = result.Value.Slots?.FirstOrDefault(item => item.Start.UtcTicks == start.UtcTicks);
        var ids = slot?.EmployeeIds ?? [];
        return Result<IReadOnlyList<Guid>>.Success(ids);
    }

    private async Task<Result<T>> SendAsync<T>(string clientName, string scope, string path, CancellationToken cancellationToken)
        where T : class
    {
        try
        {
            var token = await tokens.GetAsync(scope, cancellationToken);
            var client = clients.CreateClient(clientName);
            using var request = new HttpRequestMessage(HttpMethod.Get, path);
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            using var response = await client.SendAsync(request, cancellationToken);
            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                return Result<T>.Fail(FailureCodes.NotFound, "Booking details were not found.");
            }

            if (response.StatusCode == HttpStatusCode.BadRequest)
            {
                return Result<T>.Fail(FailureCodes.Validation, "Booking details were rejected.");
            }

            if (!response.IsSuccessStatusCode)
            {
                return Result<T>.Fail(FailureCodes.Dependency, "Booking details could not be loaded.");
            }

            var body = await response.Content.ReadFromJsonAsync<T>(Json, cancellationToken);
            return body is null
                ? Result<T>.Fail(FailureCodes.Dependency, "Booking details could not be loaded.")
                : Result<T>.Success(body);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception) when (exception is HttpRequestException or TaskCanceledException or InvalidOperationException or JsonException)
        {
            return Result<T>.Fail(FailureCodes.Dependency, "Booking details could not be loaded.");
        }
    }

    private static EmployeeSnapshot ToEmployee(EmployeePayload payload) =>
        new(payload.Id, payload.Name ?? string.Empty, payload.Active, payload.IdentityUserId);

    private sealed record PolicyPayload(
        int MinimumNoticeMinutes,
        int MaximumAdvanceDays,
        int SlotGridMinutes,
        int CancelCutoffHours,
        int RescheduleCutoffHours,
        int ReminderLeadMinutes);

    private sealed record BusinessPayload(
        Guid BusinessId,
        string? TimeZoneId,
        string? Status,
        bool AcceptsBookings,
        PolicyPayload? Policy,
        string? Name = null,
        string? ContactEmail = null);

    private sealed record ServicePayload(
        Guid Id,
        string? Name,
        bool Active,
        string? DurationMode,
        int? DurationMinutes,
        int? MinMinutes,
        int? MaxMinutes,
        int? StepMinutes,
        int BufferBeforeMinutes,
        int BufferAfterMinutes,
        string? PriceMode,
        int AmountMinor,
        string? Currency,
        IReadOnlyList<Guid>? EmployeeIds);

    private sealed record EmployeePayload(Guid Id, string? Name, bool Active, Guid? IdentityUserId);

    private sealed record SlotPayload(DateTimeOffset Start, IReadOnlyList<Guid>? EmployeeIds);

    private sealed record AvailabilityPayload(IReadOnlyList<SlotPayload>? Slots);
}
